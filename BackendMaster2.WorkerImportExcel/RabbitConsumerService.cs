using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Interfaces;
using BackendMaster2.WorkerImportExcel.Infrastructure.Settings;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace BackendMaster2.WorkerImportExcel;

/// <summary>
/// Servicio que se conecta al servidor RabbitMQ y se queda esperando mensajes.
/// </summary>
public class RabbitConsumerService : BackgroundService
{
    private const string ExcelImportQueue = "excel_import_queue";
    private readonly RabbitMqSettings _settings;
    private readonly ILogger<RabbitConsumerService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;

    public RabbitConsumerService( IOptions<RabbitMqSettings> settings, ILogger<RabbitConsumerService> logger, IServiceScopeFactory scopeFactory)
    {
        _settings = settings.Value;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    /// <summary>
    /// Ejecuta el trabajo del servicio.
    /// La aplicación lo llama sola al arrancar y lo mantiene vivo hasta que se cierra.
    /// Aquí se abre la conexión con RabbitMQ y se queda esperando indefinidamente.
    /// </summary>
    /// <param name="stoppingToken">Aviso de cierre: al pulsar Ctrl+C o apagar el servicio, este token se activa para que el método termine ordenadamente.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        ConnectionFactory factory = new ConnectionFactory
        {
            HostName = _settings.HostName,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password
        };


        try
        {
            // Abre la conexión real con el servidor RabbitMQ.
            await using IConnection connection = await factory.CreateConnectionAsync(stoppingToken);

            // Dentro de la conexión se abre un canal: la vía por la que se envían y reciben mensajes.
            await using IChannel channel =await connection.CreateChannelAsync(cancellationToken: stoppingToken);

            _logger.LogInformation("Conectado a RabbitMQ en {Host}:{Port}", _settings.HostName, _settings.Port);


            // Declara la cola de forma idempotente para asegurar que existe antes de escuchar.
            await channel.QueueDeclareAsync(
                queue: ExcelImportQueue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: stoppingToken);

            // Indica a RabbitMQ que entregue como máximo 1 mensaje sin confirmar a este consumidor.
            await channel.BasicQosAsync(
                prefetchSize: 0,
                prefetchCount: 1,
                global: false,
                cancellationToken: stoppingToken);

            // Crea el consumidor asíncrono ligado al canal de RabbitMQ.
            AsyncEventingBasicConsumer consumer = new AsyncEventingBasicConsumer(channel);

            // Registra lo que debe ejecutarse cada vez que RabbitMQ entregue un mensaje.
            consumer.ReceivedAsync += async (object sender, BasicDeliverEventArgs eventArgs) =>
            {
                // Convierte los bytes recibidos a texto UTF-8 y deserializa el JSON a DTO.
                string jsonBody = Encoding.UTF8.GetString(eventArgs.Body.Span);
                ProductExcelImportMessageDto? message = null;

                // Intenta deserializar el mensaje JSON; si falla, se rechaza el mensaje sin reencolarlo.
                try
                {
                    message = JsonSerializer.Deserialize<ProductExcelImportMessageDto>(jsonBody);
                }
                catch (JsonException ex)
                {
                    _logger.LogError(ex, "JSON malformado en el mensaje (DeliveryTag {DeliveryTag}). Se rechaza sin reencolar.", eventArgs.DeliveryTag);
                    await channel.BasicNackAsync(eventArgs.DeliveryTag,false,false,stoppingToken);
                    return;
                }

                // Justo después del try/catch de JsonSerializer.Deserialize en consumer.ReceivedAsync:
                if (message is null)
                {
                    _logger.LogWarning("El mensaje deserializado es nulo (DeliveryTag {DeliveryTag}). Se rechaza sin reencolar.", eventArgs.DeliveryTag);
                    await channel.BasicNackAsync(eventArgs.DeliveryTag,false,false,stoppingToken);
                    return;
                }
                else
                {
                    try
                    {
                        //PROCESO DE IMPORTACIÓN: llama al método que recorre las filas y da de alta los productos.
                        await ProcessImportMessageAsync(message, stoppingToken);

                        // Confirma a RabbitMQ que el mensaje ha sido procesado y puede eliminarlo de la cola.
                        await channel.BasicAckAsync(eventArgs.DeliveryTag, false, stoppingToken);
                    }
                    // Si ocurre cualquier excepción no controlada, se rechaza el mensaje sin reencolarlo para evitar bucles infinitos.
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,"Error no controlado procesando ImportId {ImportId} (DeliveryTag {DeliveryTag}). Se rechaza sin reencolar.",message.ImportId,eventArgs.DeliveryTag);
                        await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false, stoppingToken);
                    }
                }                
            };

            // Activa la escucha en la cola con confirmación manual (autoAck: false). Esto significa que el consumidor debe confirmar
            // a RabbitMQ que ha procesado el mensaje antes de que este sea eliminado de la cola. De esta forma no se pierden mensajes si el consumidor falla antes de procesarlos.
            await channel.BasicConsumeAsync(queue: ExcelImportQueue,autoAck: false,consumer: consumer,cancellationToken: stoppingToken);


            // Mantiene el servicio vivo sin consumir procesador.Termina cuando llega el aviso de cierre.
            await Task.Delay(Timeout.Infinite, stoppingToken);
           
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Worker detenido.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo conectar a RabbitMQ.");
        }
    }
    /// <summary>
    /// Recorre las filas del mensaje de importación y solicita a IProductService
    /// el alta de cada producto.
    /// </summary>
    /// <param name="message">Mensaje con los metadatos de la importación y las filas del Excel.</param>
    /// <param name="cancellationToken">Token de cancelación del servicio.</param>
    private async Task ProcessImportMessageAsync(ProductExcelImportMessageDto message, CancellationToken cancellationToken)
    {

        //Crea un scope de servicios, esto sirve porque el worker es singleton y los servicios que inyectamos (DbContext, iProductService por ejemplo) son scoped,
        //por lo que necesitamos un scope para poder inyectarlos y que el ciclo de vida de los servcicios inyectados y el worker sean compatibles.
        using IServiceScope scope = _scopeFactory.CreateScope();

        //Como el worker no puede inyectar directamente un servicio Scoped en su constructor, porque es singleton,
        //usa el IServiceScope de cada mensaje para pedir IProductService en el momento de procesar ese lote
        //y dejar que EF Core y sus dependencias vivan solo durante ese mensaje.
        IProductService productService = scope.ServiceProvider.GetRequiredService<IProductService>();
        ICatalogService catalogService = scope.ServiceProvider.GetRequiredService<ICatalogService>();
        INotificationService notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Comprueba si hay filas antes de consultar catálogos; si no hay, notifica y sale.
        if (!await TestFormatErrorAsync(notificationService: notificationService,message: message,cancellationToken: cancellationToken))        
        {
            return;
        }
        // Contadores y lista de incidencias del lote para construir el informe final.
        int createdCount = 0;
        List<ImportRowErrorDto> errors = new List<ImportRowErrorDto>();

        IEnumerable<CategoryDto> categories = await catalogService.GetAllCategoriesAsync(new BaseQueryDto());
        IEnumerable<ColorDto> colors = await catalogService.GetAllColorsAsync(new BaseQueryDto());
        IEnumerable<SizeDto> sizes = await catalogService.GetAllSizesAsync(new BaseQueryDto());
        IEnumerable<FeatureDto> features = await catalogService.GetAllFeaturesAsync(new BaseQueryDto());

        //agrupa las filas por SKU, para que cada SKU se cree una sola vez
        var groupedBySku = message.Rows.GroupBy(row => row.Sku.Trim(), StringComparer.OrdinalIgnoreCase);

        foreach (var skuGroup in groupedBySku)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string sku = skuGroup.Key;
            ProductExcelRowDto firstRow = skuGroup.First();

            try
            {

                // 1.Categoría hoja de la ruta(ej. "Calzado > Deportivo > Running"-> "Running")
                // Toma el último tramo de la ruta (ej. "Running" en "Calzado > Deportivo > Running") para buscar su Id.
                string? leafCategoryName = firstRow.Category.Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();

                CategoryDto? matchedCategory = leafCategoryName is null ? null : categories.FirstOrDefault(c => string.Equals(c.Name, leafCategoryName, StringComparison.OrdinalIgnoreCase));
                if (matchedCategory is null)
                {
                    throw new InvalidOperationException($"Categoría '{firstRow.Category}' (tramo '{leafCategoryName}') no encontrada en catálogo.");
                }

                List<Guid> categoryIds = matchedCategory is not null ? [matchedCategory.Id] : [];

            


                // 2. Colores (string? delimitado por comas, ej. "Negro, Blanco")
                // Une los colores indicados en las filas del grupo (ej. "Negro, Blanco") y busca sus Guid.

                List<string> requestedColorNames = skuGroup
                    .Select(r => r.Colors)
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .SelectMany(c => c!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                List<Guid> colorIds = new List<Guid>();

                foreach (string colorName in requestedColorNames)
                {
                    ColorDto? matchedColor = colors.FirstOrDefault(c =>
                        string.Equals(c.Name, colorName, StringComparison.OrdinalIgnoreCase));

                    if (matchedColor is null)
                    {
                        throw new InvalidOperationException($"Color '{colorName}' no encontrado en catálogo.");
                    }

                    colorIds.Add(matchedColor.Id);
                }

                // 3. Variantes / tallas (ProductSizes) por cada fila del grupo
                List<ProductSizeDto> productSizes = new List<ProductSizeDto>();
                foreach (ProductExcelRowDto row in skuGroup)
                {
                    //busca la talla en la lista de tallas, comparando tanto el nombre de la talla como el nombre del grupo de tallas (si se indica)
                    SizeDto? matchedSize = sizes.FirstOrDefault(s => string.Equals(s.Name, row.Size.Trim(), StringComparison.OrdinalIgnoreCase) && (string.IsNullOrWhiteSpace(row.SizeGroup) || string.Equals(s.SizeGroupName, row.SizeGroup.Trim(), StringComparison.OrdinalIgnoreCase)));

                    if (matchedSize is null)
                    {
                        throw new InvalidOperationException($"Talla '{row.Size}' (grupo '{row.SizeGroup}') no encontrada en catálogo.");
                    }

                    productSizes.Add(new ProductSizeDto
                    {
                        SizeId = matchedSize.Id,
                        SizeName = matchedSize.Name,
                        SizeGroupName = matchedSize.SizeGroupName,
                        Stock = row.Stock,
                        Sku = row.Sku,
                        Price = row.Price
                    });
                }

             

                // 4. Características (string? delimitado por ';' y cada par por ':', ej. "Material:Malla;Suela:Goma")
                List<ProductFeatureDto> productFeatures = new List<ProductFeatureDto>();
                if (!string.IsNullOrWhiteSpace(firstRow.Features))
                {
                    foreach (string pair in firstRow.Features.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        string[] parts = pair.Split(':', 2, StringSplitOptions.TrimEntries);
                        if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]))
                        {
                            throw new InvalidOperationException($"Formato de característica inválido: '{pair}'.");
                        }

                        string featureName = parts[0];
                        string featureValue = parts[1];

                        // Busca la característica en la lista de características del catálogo
                        FeatureDto? matchedFeature = features.FirstOrDefault(f => string.Equals(f.Name, featureName, StringComparison.OrdinalIgnoreCase));

                        if (matchedFeature is null)
                        {
                            throw new InvalidOperationException($"Característica '{featureName}' no encontrada en catálogo.");
                        }

                        // Si la característica tiene opciones, busca la opción que coincida con el valor proporcionado
                        FeatureOptionDto? matchedOption = matchedFeature.FeatureOptions?.FirstOrDefault(o =>string.Equals(o.Value, featureValue, StringComparison.OrdinalIgnoreCase));

                        productFeatures.Add(new ProductFeatureDto
                        {
                            FeatureId = matchedFeature.Id,
                            FeatureName = matchedFeature.Name,
                            DataType = matchedFeature.DataType,
                            FeatureOptionId = matchedOption?.Id,
                            FeatureOptionValue = matchedOption?.Value,
                            Value = matchedOption is null ? featureValue : null
                        });
                    }
                }

                // 5. Imágenes (ProductImages) con las URLs informadas en el grupo

                // Agrupa las URLs de imágenes, eliminando duplicados y vacíos, y crea ProductImageDto para cada una.
                List<ProductImageDto> productImages = skuGroup.Select(r => r.ImageUrl?.Trim())
                    .Where(url => !string.IsNullOrWhiteSpace(url))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select((url, index) => new ProductImageDto
                    {
                        Url = url!,
                        StorageKey = url!,
                        Order = index,
                        IsPrimary = index == 0,
                        Source = "ExcelImport",
                        CreatedAt = DateTime.UtcNow
                    })
                    .ToList();

                ProductDto productDto = new ProductDto
                {
                    Sku = firstRow.Sku,
                    Name = firstRow.Name,
                    Description = firstRow.Description,
                    Price = firstRow.Price,
                    Stock = skuGroup.Sum(r => r.Stock),
                    IsActive = firstRow.IsActive,
                    CategoryIds = [matchedCategory.Id],
                    ColorIds = colorIds,
                    ProductSizes = productSizes,
                    ProductFeatures = productFeatures,
                    ProductImages = productImages
                };
               
                await productService.CreateAsync(productDto);
                createdCount++;
            }

            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al procesar el SKU {Sku} en ImportId {ImportId}. Se omite el artículo completo.", sku, message.ImportId);
                errors.Add(new ImportRowErrorDto
                {
                    Sku = sku,
                    RowNumber = firstRow.RowNumber,
                    Code = "IMPORT_ERROR",
                    Message = ex.Message
                });
            }
        }

        int totalSkus = groupedBySku.Count();
        string finalStatus = errors.Count == 0 ? "Completed" : "CompletedWithErrors";

        // Envía el informe final de la importación al cliente conectado por SignalR, si se dispone de su identificador de conexión.
        await SendImportReportAsync(notificationService: notificationService,message: message,status: finalStatus,totalSkus: totalSkus,
                                    createdCount: createdCount,errors: errors,cancellationToken: cancellationToken);

    }

    /// <summary>
    /// Prepara el informe final de la importación y lo envía al cliente conectado
    /// por SignalR si se dispone de su identificador de conexión.
    /// </summary>
    /// <param name="notificationService">Servicio encargado de enviar avisos en tiempo real al front.</param>
    /// <param name="message">Mensaje original de la importación con datos como ImportId y SRConnectionId.</param>
    /// <param name="status">Estado final del lote (por ejemplo, completado o con errores).</param>
    /// <param name="totalSkus">Número total de artículos distintos detectados en el lote.</param>
    /// <param name="createdCount">Número de artículos creados correctamente.</param>
    /// <param name="errors">Lista de incidencias ocurridas durante el proceso.</param>
    /// <param name="cancellationToken">Aviso de cierre por si se detiene el servicio.</param>
    private static async Task SendImportReportAsync(INotificationService notificationService, ProductExcelImportMessageDto message, string status, int totalSkus,
                                                    int createdCount,List<ImportRowErrorDto> errors,CancellationToken cancellationToken)
    {
        ProductExcelImportReportDto report = new ProductExcelImportReportDto
        {
            ImportId = message.ImportId,
            FileName = message.FileName,
            Status = status,
            TotalSkus = totalSkus,
            CreatedCount = createdCount,
            FailedCount = errors.Count,
            CompletedAtUtc = DateTime.UtcNow,
            Errors = errors
        };

        if (!string.IsNullOrWhiteSpace(message.SRConnectionId))
        {
            string reportJson = JsonSerializer.Serialize(report);
            await notificationService.NotifyClientAsync(message.SRConnectionId,"OnExcelImportCompleted", reportJson, cancellationToken);
        }
    }

    /// <summary>
    /// Comprueba si el mensaje de importación tiene filas para procesar y,
    /// si viene vacío, envía un informe de error de formato por SignalR.
    /// </summary>
    /// <param name="notificationService">Servicio para enviar la notificación al cliente por SignalR.</param>
    /// <param name="message">Mensaje recibido de la cola con las filas del Excel.</param>
    /// <param name="cancellationToken">Aviso de cierre por si se detiene el servicio.</param>
    /// <returns><c>true</c> si el mensaje tiene filas para continuar; <c>false</c> si venía vacío y ya se notificó.</returns>
    private static async Task<bool> TestFormatErrorAsync(INotificationService notificationService,ProductExcelImportMessageDto message,CancellationToken cancellationToken)
    {
        if (message.Rows is not null && message.Rows.Count > 0)
        {
            return true;
        }

        List<ImportRowErrorDto> formatErrors =
            [
            new ImportRowErrorDto
            {
                Code = "INVALID_FORMAT",
                Message = "El mensaje de importación no contiene filas de productos."
            }
            ];

        await SendImportReportAsync(
            notificationService: notificationService,
            message: message,
            status: "InvalidFormat",
            totalSkus: 0,
            createdCount: 0,
            errors: formatErrors,
            cancellationToken: cancellationToken);

        return false;
    }
}