using BackendMaster2.WorkerImportExcel.Infrastructure.Settings;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace BackendMaster2.WorkerImportExcel;

/// <summary>
/// Servicio que se conecta al servidor RabbitMQ y se queda esperando mensajes.
/// </summary>
public class RabbitConsumerService : BackgroundService
{
    private readonly RabbitMqSettings _settings;
    private readonly ILogger<RabbitConsumerService> _logger;

    public RabbitConsumerService( IOptions<RabbitMqSettings> settings, ILogger<RabbitConsumerService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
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

            _logger.LogInformation("Conectado a RabbitMQ en {Host}:{Port}",_settings.HostName, _settings.Port);

            await channel.QueueDeclareAsync(
                                           queue: "excel_import_queue",
                                           durable: true,
                                           exclusive: false,
                                           autoDelete: false,
                                           arguments: null);

            // Mantiene el servicio vivo sin consumir procesador.
            // Termina cuando llega el aviso de cierre.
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
}