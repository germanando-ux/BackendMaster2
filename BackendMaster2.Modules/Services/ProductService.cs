using AutoMapper;
using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Interfaces;
using BackendMaster2.Shared.Common;
using BackendMaster2.Shared.Domain;
using BackendMaster2.Shared.Extensions;
using System.ComponentModel.DataAnnotations;
using static System.Runtime.InteropServices.JavaScript.JSType;



namespace BackendMaster2.Modules.Services
{
    /// <summary>
    /// Implementación de los casos de uso del módulo ProductManagement.
    /// </summary>
    public class ProductService : IProductService
    {
        private readonly IProductRepository _productRepository;
        private readonly IMapper _mapper;
        private readonly IAiService _aiService;
        private readonly INotificationService _notificationService;
        private readonly ICatalogService _catalogService;
        private readonly ICacheService _cacheService;
        private readonly IRabbitMqService _rabbitMqService;

        // Depende del CONTRATO, no de la clase: el repositorio real lo inyecta el DI.
        public ProductService(IProductRepository productRepository, IMapper mapper, IAiService aiService, INotificationService notificationService, ICatalogService catalogService, 
                            ICacheService cacheService, IRabbitMqService rabbitMqService)
        {
            _productRepository = productRepository;
            _mapper = mapper;
            _aiService = aiService;
            _notificationService = notificationService;
            _catalogService = catalogService;
            _cacheService = cacheService;
            _rabbitMqService = rabbitMqService;
        }

        /// <summary>
        /// consulta general
        /// </summary>
        /// <param name="query"></param>
        /// <returns></returns>
        public async Task<IEnumerable<ProductDto>> GetAllProductsAsync(BaseQueryDto query)
        {
            //detectamos si la consulta es "base" (sin searchTerm y con isActive true o null) para poder cachearla. Si no es base, no la cacheamos.
            string cachekey = $"maestros:products:{(query.IsActive == true ? "actives" : "all")}";
            bool isBaseQuery = string.IsNullOrWhiteSpace(query.SearchTerm);

            if (isBaseQuery)
            {
                List<ProductDto> cachedProducts = await _cacheService.GetCacheAsync<List<ProductDto>>(cachekey);
                if (cachedProducts != null)
                {
                    return cachedProducts;
                }
            }
            var products = await _productRepository.GetAllProductsAsync(query);
            List<ProductDto> productsDto = products.Select(p => _mapper.Map<ProductDto>(p)).ToList();

            // Guardamos en caché si es una consulta base
            if (isBaseQuery)
            {
                await _cacheService.SetCacheAsync<List<ProductDto>>(cachekey, productsDto);
            }
            return productsDto;
        }

  

        public async Task<ProductDetailDto> GetByIdAsync(Guid id)
        {
            
            var productDetail = await _productRepository.GetProductDetailByIdAsync(id);

            if (productDetail is null)
            {
                throw new NotFoundException($"No existe ningún producto con el id {id}.");
            }

            return productDetail; 
        }

        /// <summary>
        /// Creación de producto
        /// </summary>
        /// <param name="productDto"></param>
        /// <returns></returns>
        /// <exception cref="DuplicateResourceException"></exception>
        public async Task<ProductDto> CreateAsync(ProductDto productDto)
        {
            // REGLA DE NEGOCIO: el SKU no puede estar duplicado.
            var existing = await _productRepository.GetBySkuAsync(productDto.Sku);
            if (existing is not null)
            {
                throw new DuplicateResourceException($"Ya existe un producto con el SKU '{productDto.Sku}'.");
            }

            // 1. Mapeamos los campos básicos (Sku, Name, Price, etc.) a la entidad
            Product newProduct = _mapper.Map<Product>(productDto);
            //generamos el embedding de la descripción usando el servicio de IA
            newProduct.Embedding = await _aiService.GenerateEmbeddingAsync(productDto.Description);
            // 2. Traducimos la lista de ColorIds del DTO a entidades ProductOption
            newProduct.ProductOptions = productDto.ColorIds.Select(colorId => new ProductOption
            {
                ProductId = newProduct.Id, // Se asignará al guardar, pero lo ponemos por claridad
                ColorId = colorId
            }).ToList();

            newProduct.ProductCategories = productDto.CategoryIds.Select(CategoryId => new ProductCategory
            {
                ProductId = newProduct.Id, // Se asignará al guardar, pero lo ponemos por claridad
                CategoryId = CategoryId
            }).ToList();

            //añadimos los nuevos Marketplaces. EF Core se encarga de los DELETE/INSERT.
            newProduct.ProductMarketplaces = productDto.ProductMarketplaces.Select(pmDto => new ProductMarketplace
            {
                ProductId = newProduct.Id,
                MarketplaceId = pmDto.MarketplaceId,     
                ExternalCode = pmDto.ExternalCode,
                LastSyncedAt = pmDto.LastSyncedAt
            }).ToList();

            //añadimos los nuevos DataSources. EF Core se encarga de los DELETE/INSERT.
            newProduct.ProductDataSources = productDto.ProductDataSources.Select(pdsDto => new ProductDataSource
            {
                ProductId = newProduct.Id,
                DataSourceId = pdsDto.DataSourceId,
                ExternalCode = pdsDto.ExternalCode,
                LastSyncedAt = pdsDto.LastSyncedAt
            }).ToList();


            //añadimos las tallas . EF Core se encarga de los DELETE/INSERT.
            newProduct.ProductSizes = productDto.ProductSizes.Select(psDto => new ProductSize
            {
                ProductId = newProduct.Id,
                SizeId = psDto.SizeId,
                Stock = psDto.Stock,
                Sku = psDto.Sku,
                Price = psDto.Price
            }).ToList();

            //añadimos las características . EF Core se encarga de los DELETE/INSERT.
            newProduct.ProductFeatures = productDto.ProductFeatures.Select(pfDto => new ProductFeature
            {
                ProductId = newProduct.Id,
                FeatureId = pfDto.FeatureId,
                Value = pfDto.Value,
                FeatureOptionId = pfDto.FeatureOptionId,
                ChannelId = pfDto.ChannelId
            }).ToList();


            // Añadimos las imágenes. EF Core se encarga del INSERT en cascada.
            newProduct.ProductImages = productDto.ProductImages?.Select(imgDto => new ProductImage
            {
                ProductId = newProduct.Id, // Se resolverá al guardar
                StorageKey = imgDto.StorageKey,
                Url = imgDto.Url,
                AltText = imgDto.AltText,
                Order = imgDto.Order,
                IsPrimary = imgDto.IsPrimary,
                Source = imgDto.Source,
                ExternalId = imgDto.ExternalId,
                CreatedAt = DateTime.UtcNow
            }).ToList() ?? new List<ProductImage>();

            // 3. Guardamos la entidad (EF Core insertará el producto y sus opciones en cascada)
            await _productRepository.CreateAsync(newProduct);

            // Invalidación de caché
            await _cacheService.RemoveAsync("maestros:products:actives");
            await _cacheService.RemoveAsync("maestros:products:all");

            // 4. Devolvemos el DTO con el Id ya generado por la base de datos
            return _mapper.Map<ProductDto>(newProduct);
        }

        public async Task<ProductDto> UpdateAsync(ProductDto productDto)
        {
             await validateProductAsync(productDto);

            
            // 1. Cargo la entidad RASTREADA (la que vive en la memoria del DbContext).
            Product? existing = await _productRepository.GetByIdAsync(productDto.Id);
            if (existing is null)
            {
                throw new NotFoundException($"No existe ningún producto con el id {productDto.Id}.");
            }

            // 2. REGLA: si el SKU cambió, el nuevo también debe estar libre.
            if (!string.Equals(existing.Sku, productDto.Sku, StringComparison.OrdinalIgnoreCase))
            {
                var skuOcupado = await _productRepository.GetBySkuAsync(productDto.Sku);
                if (skuOcupado is not null)
                {
                    throw new DuplicateResourceException($"Ya existe un producto con el SKU '{productDto.Sku}'.");
                }
            }

            // 3. Copio los cambios SOBRE la entidad rastreada: el tracker los
            //    detectará y el SaveChanges del repositorio generará el UPDATE.

            existing.Sku = productDto.Sku;
            existing.Name = productDto.Name;
            // Generamos el embedding de la descripción usando el servicio de IA
            // Solo regeneramos el embedding si cambió la descripción o aún no existe.
            // El embedding depende únicamente de la descripción: mismo texto → mismo vector.
            if (!string.Equals(existing.Description, productDto.Description, StringComparison.Ordinal)
                || existing.Embedding is null)
            {
                existing.Embedding = await _aiService.GenerateEmbeddingAsync(productDto.Description);
            }
            existing.Description = productDto.Description;
            existing.Price = productDto.Price;
            existing.Stock = productDto.Stock;
            existing.IsActive = productDto.IsActive;

            // 4. LÓGICA DE COLORES (Patrón Clear + AddRange)
            // Borramos las opciones actuales y añadimos las nuevas. EF Core se encarga de los DELETE/INSERT.
            existing.ProductOptions.Clear();
            foreach (var colorId in productDto.ColorIds)
            {
                existing.ProductOptions.Add(new ProductOption { ColorId = colorId });
            }

            // LÓGICA DE CATEGORÍAS (Patrón Clear + AddRange)
            //borramos las categorías actuales y añadimos las nuevas. EF Core se encarga de los DELETE/INSERT.
            existing.ProductCategories.Clear();
            foreach (var categoryId in productDto.CategoryIds)
            {
                existing.ProductCategories.Add(new ProductCategory { CategoryId = categoryId });
            }



            //borramos los marketplaces actuales y añadimos los nuevos. EF Core se encarga de los DELETE/INSERT.
            //en este caso no es una lista de ids, sino un DTO completo con marketplaceId, externalCode y lastSyncedAt
            existing.ProductMarketplaces.Clear();
            foreach (var pmDto in productDto.ProductMarketplaces)
            {
                existing.ProductMarketplaces.Add(new ProductMarketplace
                {
                    ProductId = existing.Id,
                    MarketplaceId = pmDto.MarketplaceId,
                    ExternalCode = pmDto.ExternalCode,
                    LastSyncedAt = pmDto.LastSyncedAt
                });
            }

            //borramos los datasources actuales y añadimos los nuevos. EF Core se encarga de los DELETE/INSERT.
            //en este caso no es una lista de ids, sino un DTO completo con SizeId, Stock, Sku y Price
            existing.ProductDataSources.Clear();
            foreach (var pdsDto in productDto.ProductDataSources)
            {
                existing.ProductDataSources.Add(new ProductDataSource
                {
                    ProductId = existing.Id,
                    DataSourceId = pdsDto.DataSourceId,
                    ExternalCode = pdsDto.ExternalCode,
                    LastSyncedAt = pdsDto.LastSyncedAt
                });
            }

            //borramos las tallas actuales y añadimos los nuevos. EF Core se encarga de los DELETE/INSERT.
            //en este caso no es una lista de ids, sino un DTO completo con datasourceId, externalCode y lastSyncedAt
            existing.ProductSizes.Clear();
            foreach (var psDto in productDto.ProductSizes)
            {
                existing.ProductSizes.Add(new ProductSize
                {
                    ProductId = existing.Id,
                    SizeId = psDto.SizeId,
                    Stock = psDto.Stock,
                    Sku = psDto.Sku,
                    Price = psDto.Price
                });
            }

            //borramos las características actuales y añadimos los nuevos. EF Core se encarga de los DELETE/INSERT. 
            existing.ProductFeatures.Clear();
            foreach (var pfDto in productDto.ProductFeatures)
            {
                existing.ProductFeatures.Add(new ProductFeature
                {
                    ProductId = existing.Id,
                    FeatureId = pfDto.FeatureId,
                    Value = pfDto.Value,
                    FeatureOptionId = pfDto.FeatureOptionId,
                    ChannelId = pfDto.ChannelId
                });
            }

            // LÓGICA DE IMÁGENES (Patrón Clear + Add)
            existing.ProductImages.Clear();
            if (productDto.ProductImages != null)
            {
                foreach (var imgDto in productDto.ProductImages)
                {
                    existing.ProductImages.Add(new ProductImage
                    {
                        ProductId = existing.Id,
                        StorageKey = imgDto.StorageKey,
                        Url = imgDto.Url,
                        AltText = imgDto.AltText,
                        Order = imgDto.Order,
                        IsPrimary = imgDto.IsPrimary,
                        Source = imgDto.Source,
                        ExternalId = imgDto.ExternalId,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }


            // 5. Guardamos
            await _productRepository.UpdateAsync(existing);

            // Invalidación de caché
            await _cacheService.RemoveAsync("maestros:products:actives");
            await _cacheService.RemoveAsync("maestros:products:all");

            return _mapper.Map<ProductDto>(existing);


        }

        /// <summary>
        /// Valida las reglas de negocio para un producto.
        /// </summary>
        /// <param name="productDto"></param>
        /// <returns></returns>
        /// <exception cref="BusinessRuleException"></exception>
        private async Task validateProductAsync(ProductDto productDto)
        {
            var validationErrors = new List<string>();

            if (productDto.CategoryIds == null || !productDto.CategoryIds.Any())
            {
                return;
            }


            var categoryId = productDto.CategoryIds.First();

            IEnumerable<CategoryFeaturesDto> mandatoryFeatures = await _catalogService.GetMandatoryFeaturesAsync(categoryId);
            if (!mandatoryFeatures.Any())
            {
                return; // No hay reglas, salimos rápido
            }


            foreach (var feature in mandatoryFeatures)
            {
                var productFeature = productDto.ProductFeatures?.FirstOrDefault(f => f.FeatureId == feature.FeatureId);

                // Caso A: La característica obligatoria no está en la lista del DTO
                if (productFeature == null)
                {
                    validationErrors.Add($"La característica '{feature.FeatureName}' es obligatoria para esta categoría.");
                    continue; // Pasamos a la siguiente, no tiene sentido comprobar el valor
                }

                // Caso B: Está en la lista, pero no tiene valor. 
                // OJO: Debemos comprobar tanto 'Value' (para texto/número) como 'FeatureOptionId' (para listas)
                bool hasValue = !string.IsNullOrEmpty(productFeature.Value) || productFeature.FeatureOptionId.HasValue;

                if (!hasValue)
                {
                    validationErrors.Add($"La característica '{feature.FeatureName}' debe tener un valor informado.");
                }
             
            }

            if (validationErrors.Any())
            {
                throw new BusinessRuleException(string.Join(" ", validationErrors));
            }

        }

        public async Task DeleteAsync(Guid id)
        {
            var existing = await _productRepository.GetByIdAsync(id);
            if (existing is null)
            {
                throw new NotFoundException($"No existe ningún producto con el id {id}.");
            }

            await _productRepository.DeleteAsync(id);

            // Invalidación de caché
            await _cacheService.RemoveAsync("maestros:products:actives");
            await _cacheService.RemoveAsync("maestros:products:all");
        }


        /// <summary>
        /// llama a un método de ia de qewn que enriquece el código
        /// </summary>
        /// <param name="dto"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public async Task ProcessEnrichDescriptionAsync(EnrichDescriptionRequestDto dto, CancellationToken cancellationToken = default)
        {
            // 1. Construimos el prompt usando el método privado
            var prompt = BuildEnrichmentPrompt(dto);

            // 2. Llamamos al servicio de IA
            var enrichedDescription = await _aiService.GenerateTextAsync(prompt, cancellationToken);

            // 3. Notificar por SignalR al cliente (Paso posterior)            
            // En ProcessEnrichDescriptionAsync:            
            await _notificationService.NotifyClientAsync(dto.SRConnectionId,"OnTaskCompleted",enrichedDescription,cancellationToken);
        }

        /// <summary>
        /// Rellena el DTO ProductExcelImportMessageDto con la información de la importación y lo envía al servicio de cola de RabbitMQ para su procesamiento asíncrono.
        /// </summary>
        /// <param name="srConnectionId"></param>
        /// <param name="fileName"></param>
        /// <param name="products"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public async Task<ProductExcelImportMessageDto> ImportExcelRowsAsync(string srConnectionId,string fileName, List<ProductExcelRowDto> products, CancellationToken cancellationToken = default)
        {
            var message = new ProductExcelImportMessageDto
            {
                ImportId = Guid.NewGuid(),
                SRConnectionId = srConnectionId,
                FileName = fileName,
                RequestedAtUtc = DateTime.UtcNow,
                Rows = products
            };

            await _rabbitMqService.ImportExcelQueueAsync(message, cancellationToken);

            return message;
        }

        /// <summary>
        /// LLama al servicio de chat de IA para traducir la consulta del usuario a un JSON con la intención de búsqueda de producto.
        /// Convierte en vectores la consulta de texto y la de color
        /// Llama al repositorio para hacer la búsqueda híbrida.
        /// </summary>
        /// <param name="query"></param>
        /// <returns></returns>
        public async Task<IEnumerable<ProductSearchHybridDto>> GetAllProductsHybridSearchAsync(string query, CancellationToken cancellationToken = default)
        {
            QueryHybridProductDto queryHybrid = new QueryHybridProductDto
            {
                topK = 5,
                ColorVector = null,
                ProductVector = null,
                MaxPrice = null,
                MinStock = null
            };

            // 1. Llamamos al servicio de IA para traducir la consulta del usuario a un JSON con la intención de búsqueda de producto.
            SearchProductIntentDto searchIntent = await _aiService.GenerateProductSearchIntent(query, cancellationToken);

            // 2. Convertimos en vectores la descripción de producto y la de color usando el servicio de IA
            if (!string.IsNullOrWhiteSpace(searchIntent.ProductQuery))
            {
                queryHybrid.ProductVector = await _aiService.GenerateEmbeddingAsync(searchIntent.ProductQuery, cancellationToken);
            }
            if (!string.IsNullOrWhiteSpace(searchIntent.ColorQuery))
            {
                queryHybrid.ColorVector = await _aiService.GenerateEmbeddingAsync(searchIntent.ColorQuery, cancellationToken);
            }
            queryHybrid.MaxPrice = searchIntent.MaxPrice;
            queryHybrid.MinPrice = searchIntent.MinPrice;
            queryHybrid.MinStock = searchIntent.MinStock;
            queryHybrid.SizeNames = searchIntent.SizeNames ?? new List<string>();


            //LLAMAMOS AL REPOSITORIO PARA HACER LA BÚSQUEDA HÍBRIDA
            IEnumerable<ProductSearchHybridResult> products = await _productRepository.GetAllProductsHybridSearchAsync(queryHybrid);



            //Mapeamos los resultados a ProductDto y asignamos el score de similitud a cada registro 
            //porque devolvemos un DTO de respuesta para el endpoint de búsqueda híbrida: ProductSearchHybridDto
            return products.Select(r =>
            {
                // mapper  para transformar la entidad Product en ProductDto 
                var dto = _mapper.Map<ProductDto>(r.Product);
                // Asignamos manualmente el score que el mapper no tiene 
                return new ProductSearchHybridDto(dto, r.SimilarityScore);
               
            });
        }

   

        /// <summary>
        /// Construye el prompt para la IA (Qwen) a partir de la información del DTO.
        /// </summary>
        private string BuildEnrichmentPrompt(EnrichDescriptionRequestDto dto)
        {
            string colorsText = dto.Colors.Any()
                ? string.Join(", ", dto.Colors)
                : "No especificados";

            string categoriesText = !string.IsNullOrWhiteSpace(dto.Categories)
                ? dto.Categories
                : "No especificada";

            string featuresText = dto.Features != null && dto.Features.Any()
                ? string.Join(", ", dto.Features.Select(f => $"{f.Key}: {f.Value}"))
                : "No especificadas";

            return $"""
            Eres un experto en redactar fichas de producto de comercio electrónico de alta conversión.
            Tu tarea es mejorar y enriquecer la descripción comercial de un producto, integrando de forma natural y fluida la información de contexto proporcionada.

            Información del producto:
            - Categoría: {categoriesText}
            - Descripción actual: {dto.CurrentDescription}
            - Características clave: {featuresText}
            - Colores disponibles: {colorsText}
            - Precio de referencia: Desde {dto.Price:C}

            Requisitos de redacción:
            1. Integra las "Características clave" y la "Categoría" de forma orgánica en el texto, no como una lista robótica.
            2. Resalta el valor del producto y su relación calidad-precio.
            3. Mantén un tono profesional, atractivo y orientado a la venta.
            4. Devuelve ÚNICAMENTE el texto enriquecido, sin introducciones, sin comillas y sin comentarios adicionales.
            """;
        }

    
    }
}
