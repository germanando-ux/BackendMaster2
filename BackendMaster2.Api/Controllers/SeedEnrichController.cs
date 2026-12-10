using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Interfaces;
using BackendMaster2.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendMaster2.Api.Controllers;

/// <summary>
/// Seed de enriquecimiento del catálogo.
/// 1) Corrige erratas y completa el árbol de categorías respetando el existente.
/// 2) Puebla las ramas vacías con productos nuevos.
/// 3) Asigna categoría, tallas/stock/precio por variante, features obligatorias y canales
///    a los productos mock existentes.
/// No toca Description (cero coste de IA) ni los productos con datos medidos a mano.
/// </summary>
[ApiController]
[Route("api/seed")]
public class SeedEnrichController : ControllerBase
{
    private readonly ICatalogService _catalogService;
    private readonly IProductService _productService;
    private readonly IMasterDataService _masterDataService;
    private readonly Random _random = new Random();

    // Datos medidos a mano por Germán: intocables.
    private static readonly HashSet<string> SkusProtegidos =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ABR-LAN-021", "CAL-ACT-0026" };

    private static readonly string[] OrdenEU = { "36", "38", "40", "42", "44", "46", "48" };
    private static readonly string[] OrdenINT = { "XS", "S", "M", "L", "XL", "XXL" };

    public SeedEnrichController(
        ICatalogService catalogService,
        IProductService productService,
        IMasterDataService masterDataService)
    {
        _catalogService = catalogService;
        _productService = productService;
        _masterDataService = masterDataService;
    }

    private sealed record Plantilla(
        string Clave,
        string Ruta,
        string GrupoTallas,
        string[] Materiales,
        string? DescripcionMock,
        decimal PrecioMin,
        decimal PrecioMax);

    private static readonly Plantilla[] Plantillas =
    {
        new Plantilla("Zapatillas", "Calzado|Zapatillas Deportivas|Zapatillas Balonmano", "EU",
            new[] { "Cuero", "Poliéster" }, null, 0m, 0m),
        new Plantilla("Camiseta", "Ropa|Camisetas", "INT",
            new[] { "Algodón", "Poliéster" }, null, 0m, 0m),
        new Plantilla("Pantalón", "Ropa|Pantalones", "INT",
            new[] { "Poliéster", "Algodón" }, null, 0m, 0m),
        new Plantilla("Chaqueta", "Ropa|Abrigos|Chaquetas", "INT",
            new[] { "Poliéster" }, null, 0m, 0m),
        new Plantilla("Sudadera", "Ropa|Sudaderas", "INT",
            new[] { "Algodón" }, null, 0m, 0m),
        new Plantilla("Shorts", "Ropa|Pantalones|Shorts", "INT",
            new[] { "Poliéster" }, null, 0m, 0m),
        new Plantilla("Chaleco", "Ropa|Abrigos|Chalecos", "INT",
            new[] { "Poliéster" }, null, 0m, 0m),
        new Plantilla("Calcetines", "Ropa|Complementos|Calcetines", "INT",
            new[] { "Algodón", "Poliéster" }, null, 0m, 0m),
        new Plantilla("Mochila", "Deportes|Accesorios|Mochilas", "Única",
            new[] { "Poliéster" }, null, 0m, 0m),
        new Plantilla("Gorra", "Deportes|Accesorios|Gorras", "Única",
            new[] { "Algodón", "Poliéster" }, null, 0m, 0m),
        new Plantilla("Guantes", "Deportes|Accesorios|Guantes", "INT",
            new[] { "Poliéster", "Cuero" }, null, 0m, 0m),
        new Plantilla("Reloj", "Electrónica|Wearables|Relojes deportivos", "Única",
            new[] { "Cuero", "Poliéster" }, null, 0m, 0m),

        // Plantillas nuevas para poblar Balones y Portátiles.
        new Plantilla("Balón de fútbol", "Deportes|Balones|Balones de fútbol", "Única",
            new[] { "Cuero", "Poliéster" },
            "balón de fútbol profesional con cubierta termossellada sin costuras y vejiga de látex. " +
            "Superficie texturizada para un control preciso del vuelo y absorción mínima de agua.",
            24.99m, 89.99m),
        new Plantilla("Balón de baloncesto", "Deportes|Balones|Balones de baloncesto", "Única",
            new[] { "Cuero", "Poliéster" },
            "balón de baloncesto con cubierta de cuero compuesto y canales profundos para un agarre superior. " +
            "Interior de nylon enrollado que mantiene la esfericidad tras uso intensivo en pista.",
            29.99m, 99.99m),
        new Plantilla("Portátil", "Electrónica|Ordenadores|Portátiles", "Única",
            new[] { "Aluminio" },
            "portátil de 15 pulgadas con chasis de aluminio, pantalla de alta resolución y refrigeración por doble ventilador. " +
            "Teclado retroiluminado, batería de larga duración y conectividad inalámbrica de última generación.",
            649.99m, 1899.99m)
    };

    [Authorize]
    [HttpPost("enrich-catalog")]
    public async Task<ActionResult<SeedEnrichResultDto>> EnrichCatalogAsync(CancellationToken cancellationToken)
    {
        SeedEnrichResultDto result = new SeedEnrichResultDto();
        DateTime inicio = DateTime.UtcNow;

        try
        {
            // ── FASE 0: maestros ────────────────────────────────────────────────
            List<CategoryDto> categorias = (await _catalogService.GetAllCategoriesAsync(new BaseQueryDto())).ToList();
            List<SizeGroupDto> grupos = (await _catalogService.GetAllSizeGroupsAsync(new BaseQueryDto())).ToList();
            List<SizeDto> tallas = (await _catalogService.GetAllSizesAsync(new BaseQueryDto())).ToList();
            List<FeatureDto> features = (await _catalogService.GetAllFeaturesAsync(new BaseQueryDto())).ToList();
            List<FeatureOptionDto> opciones = (await _catalogService.GetAllFeatureOptionsAsync(new BaseQueryDto())).ToList();

            // ── FASE 1: errata Citurones → Cinturones ───────────────────────────
            CategoryDto? errata = categorias.FirstOrDefault(c =>
                string.Equals(c.Name, "Citurones", StringComparison.OrdinalIgnoreCase));

            if (errata is not null)
            {
                // Leemos por id para traer sus CategoryFeatures reales y no perderlas.
                CategoryDto? completa = await _catalogService.GetCategoryByIdAsync(errata.Id);
                if (completa is not null)
                {
                    completa.Name = "Cinturones";
                    await _catalogService.UpdateCategoryAsync(completa);
                    result.CategoriesRenamed++;
                }
            }

            // ── FASE 2: completar el árbol (idempotente por Nombre + ParentId) ──
            categorias = (await _catalogService.GetAllCategoriesAsync(new BaseQueryDto())).ToList();
            Dictionary<string, Guid> indice = ConstruirIndice(categorias);

            foreach (Plantilla plantilla in Plantillas)
            {
                Guid hoja = await AsegurarRutaAsync(plantilla.Ruta, indice, result);
                if (hoja == Guid.Empty)
                {
                    result.Warnings.Add($"No se pudo resolver la ruta '{plantilla.Ruta}'.");
                }
            }

            // ── FASE 3: grupo de tallas "Única" ─────────────────────────────────
            SizeGroupDto? grupoUnica = grupos.FirstOrDefault(g =>
                string.Equals(g.Name, "Única", StringComparison.OrdinalIgnoreCase));

            if (grupoUnica is null)
            {
                grupoUnica = await _catalogService.CreateSizeGroupAsync(
                    new SizeGroupDto { Name = "Única", IsActive = true });
                grupos.Add(grupoUnica);
                result.SizeGroupsCreated++;
            }

            bool hayTallaUnica = tallas.Any(t => t.SizeGroupId == grupoUnica.Id &&
                string.Equals(t.Name, "Única", StringComparison.OrdinalIgnoreCase));

            if (!hayTallaUnica)
            {
                SizeDto tallaUnica = await _catalogService.CreateSizeAsync(
                    new SizeDto { Name = "Única", SizeGroupId = grupoUnica.Id, IsActive = true });
                tallas.Add(tallaUnica);
                result.SizesCreated++;
            }

            // ── FASE 4: materiales creíbles para electrónica ────────────────────
            FeatureDto? material = features.FirstOrDefault(f =>
                string.Equals(f.Name, "Material", StringComparison.OrdinalIgnoreCase));

            if (material is not null)
            {
                HashSet<string> valoresMaterial = opciones
                    .Where(o => o.FeatureId == material.Id)
                    .Select(o => o.Value.ToLowerInvariant())
                    .ToHashSet();

                foreach (string valor in new[] { "Aluminio", "Plástico" })
                {
                    if (valoresMaterial.Contains(valor.ToLowerInvariant())) continue;

                    FeatureOptionDto nueva = await _catalogService.CreateFeatureOptionAsync(
                        new FeatureOptionDto { FeatureId = material.Id, Value = valor });
                    opciones.Add(nueva);
                    result.FeatureOptionsCreated++;
                }
            }

            // Recargamos tras las altas.
            categorias = (await _catalogService.GetAllCategoriesAsync(new BaseQueryDto())).ToList();
            indice = ConstruirIndice(categorias);
            tallas = (await _catalogService.GetAllSizesAsync(new BaseQueryDto())).ToList();
            opciones = (await _catalogService.GetAllFeatureOptionsAsync(new BaseQueryDto())).ToList();

            List<DataSourceDto> origenes = (await _masterDataService.GetAllDataSourcesAsync(new BaseQueryDto())).ToList();
            List<MarketplaceDto> marketplaces = (await _masterDataService.GetAllMarketplacesAsync(new BaseQueryDto())).ToList();
            List<ColorDto> colores = (await _catalogService.GetAllColorsAsync(new BaseQueryDto())).ToList();
            List<Guid> colorIds = colores.Select(c => c.Id).ToList();

            if (origenes.Count == 0) result.Warnings.Add("No hay DataSources: se omiten canales de origen.");

            // ── FASE 5: productos nuevos en las ramas vacías ────────────────────
            foreach (Plantilla plantilla in Plantillas.Where(p => p.DescripcionMock is not null))
            {
                Guid categoriaId = ResolverRuta(plantilla.Ruta, indice);
                if (categoriaId == Guid.Empty) continue;

                for (int i = 1; i <= 8; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string sku = $"{Prefijo(plantilla.Clave)}-NEW-{i:D4}";

                    try
                    {
                        decimal precioBase = Math.Round(
                            plantilla.PrecioMin +
                            ((decimal)_random.NextDouble() * (plantilla.PrecioMax - plantilla.PrecioMin)), 2);

                        List<ProductSizeDto> variantes = ConstruirVariantes(sku, precioBase, plantilla, grupos, tallas);

                        ProductDto nuevo = new ProductDto
                        {
                            Sku = sku,
                            Name = $"{plantilla.Clave} Pro {i:D3}",
                            Description = plantilla.DescripcionMock!,
                            IsActive = true,
                            ColorIds = colorIds.OrderBy(_ => Guid.NewGuid()).Take(3).ToList(),
                            CategoryIds = new List<Guid> { categoriaId },
                            ProductSizes = variantes,
                            // En los nuevos los campos residuales nacen coherentes con las variantes.
                            Price = variantes.Count > 0 ? variantes.Min(v => v.Price) ?? precioBase : precioBase,
                            Stock = variantes.Sum(v => v.Stock)
                        };

                        nuevo.ProductFeatures = await ConstruirFeaturesAsync(
                            categoriaId, plantilla, new List<ProductFeatureDto>(), features, opciones);

                        AsignarCanales(nuevo, sku, origenes, marketplaces, result);

                        await _productService.CreateAsync(nuevo);
                        result.ProductsCreated++;
                        result.ProductSizesCreated += variantes.Count;

                        // CreateAsync genera embedding: respetamos el ritmo del proveedor.
                        await Task.Delay(1100, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"Alta '{sku}': {ex.Message}");
                    }
                }
            }

            // ── FASE 6: enriquecer los existentes ───────────────────────────────
            // Del listado solo usamos Id/Sku/Name: sus colecciones vienen vacías.
            List<ProductDto> listado = (await _productService.GetAllProductsAsync(new BaseQueryDto())).ToList();

            foreach (ProductDto resumen in listado)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (SkusProtegidos.Contains(resumen.Sku))
                {
                    result.ProductsSkippedProtected++;
                    continue;
                }

                Plantilla? plantilla = DetectarPlantilla(resumen.Name);
                if (plantilla is null)
                {
                    result.ProductsSkippedNoTemplate++;
                    continue;
                }

                try
                {
                    // Lectura completa y fiable: proyección explícita del detalle.
                    ProductDetailDto detalle = await _productService.GetByIdAsync(resumen.Id);

                    if (detalle.ProductSizes.Count > 0)
                    {
                        result.ProductsSkippedWithSizes++;
                        continue;
                    }

                    Guid categoriaId = ResolverRuta(plantilla.Ruta, indice);
                    if (categoriaId == Guid.Empty)
                    {
                        result.Warnings.Add($"'{resumen.Sku}': ruta '{plantilla.Ruta}' no resuelta.");
                        continue;
                    }

                    // Mapeo COMPLETO: UpdateAsync hace Clear()+Add() de todo.
                    ProductDto actualizacion = MapearDetalle(detalle);

                    actualizacion.CategoryIds = new List<Guid> { categoriaId };
                    actualizacion.ProductSizes = ConstruirVariantes(detalle.Sku, detalle.Price, plantilla, grupos, tallas);
                    actualizacion.ProductFeatures = await ConstruirFeaturesAsync(
                        categoriaId, plantilla, detalle.ProductFeatures, features, opciones);

                    AsignarCanales(actualizacion, detalle.Sku, origenes, marketplaces, result);

                    // Description NO se toca → el embedding no se regenera.
                    await _productService.UpdateAsync(actualizacion);

                    result.ProductsEnriched++;
                    result.ProductSizesCreated += actualizacion.ProductSizes.Count;
                    result.ProductFeaturesCreated += actualizacion.ProductFeatures.Count;
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"'{resumen.Sku}': {ex.Message}");
                }
            }

            result.TotalTimeSeconds = (int)(DateTime.UtcNow - inicio).TotalSeconds;
            return Ok(result);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message, stackTrace = ex.StackTrace });
        }
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private static string Prefijo(string clave)
    {
        string limpia = new string(clave.Where(char.IsLetter).ToArray()).ToUpperInvariant();
        return limpia.Length >= 3 ? limpia.Substring(0, 3) : limpia.PadRight(3, 'X');
    }

    private static string ClaveCategoria(Guid padreId, string nombre)
        => $"{(padreId == Guid.Empty ? "root" : padreId.ToString())}|{nombre.Trim().ToLowerInvariant()}";

    private static Dictionary<string, Guid> ConstruirIndice(List<CategoryDto> categorias)
    {
        Dictionary<string, Guid> indice = new Dictionary<string, Guid>();
        foreach (CategoryDto categoria in categorias)
        {
            indice[ClaveCategoria(categoria.ParentId ?? Guid.Empty, categoria.Name)] = categoria.Id;
        }
        return indice;
    }

    private static Guid ResolverRuta(string ruta, Dictionary<string, Guid> indice)
    {
        Guid padreId = Guid.Empty;
        foreach (string tramo in ruta.Split('|'))
        {
            if (!indice.TryGetValue(ClaveCategoria(padreId, tramo), out Guid actual)) return Guid.Empty;
            padreId = actual;
        }
        return padreId;
    }

    private async Task<Guid> AsegurarRutaAsync(string ruta, Dictionary<string, Guid> indice, SeedEnrichResultDto result)
    {
        Guid padreId = Guid.Empty;

        foreach (string tramo in ruta.Split('|'))
        {
            string nombre = tramo.Trim();
            string clave = ClaveCategoria(padreId, nombre);

            if (indice.TryGetValue(clave, out Guid existente))
            {
                result.CategoriesReused++;
                padreId = existente;
                continue;
            }

            CategoryDto creada = await _catalogService.CreateCategoryAsync(new CategoryDto
            {
                Name = nombre,
                IsActive = true,
                ParentId = padreId == Guid.Empty ? null : padreId
            });

            indice[clave] = creada.Id;
            result.CategoriesCreated++;
            padreId = creada.Id;
        }

        return padreId;
    }

    private static Plantilla? DetectarPlantilla(string nombreProducto)
    {
        // Las claves más largas primero: "Balón de baloncesto" antes que cualquier prefijo común.
        return Plantillas
            .OrderByDescending(p => p.Clave.Length)
            .FirstOrDefault(p => nombreProducto.Contains(p.Clave, StringComparison.OrdinalIgnoreCase));
    }

    private List<SizeDto> ObtenerTallasOrdenadas(string grupo, List<SizeGroupDto> grupos, List<SizeDto> tallas)
    {
        SizeGroupDto? g = grupos.FirstOrDefault(x =>
            string.Equals(x.Name, grupo, StringComparison.OrdinalIgnoreCase));
        if (g is null) return new List<SizeDto>();

        List<SizeDto> delGrupo = tallas.Where(t => t.SizeGroupId == g.Id).ToList();
        string[] orden = grupo switch
        {
            "EU" => OrdenEU,
            "INT" => OrdenINT,
            _ => new[] { "Única" }
        };

        List<SizeDto> ordenadas = new List<SizeDto>();
        foreach (string nombre in orden)
        {
            SizeDto? talla = delGrupo.FirstOrDefault(t =>
                string.Equals(t.Name, nombre, StringComparison.OrdinalIgnoreCase));
            if (talla is not null) ordenadas.Add(talla);
        }
        return ordenadas;
    }

    private List<ProductSizeDto> ConstruirVariantes(
        string skuPadre, decimal precioBase, Plantilla plantilla,
        List<SizeGroupDto> grupos, List<SizeDto> tallas)
    {
        List<SizeDto> ordenadas = ObtenerTallasOrdenadas(plantilla.GrupoTallas, grupos, tallas);
        List<SizeDto> elegidas = ordenadas;

        // Subconjunto contiguo realista: no todas las tallas existen en todos los modelos.
        if (plantilla.GrupoTallas != "Única" && ordenadas.Count > 3)
        {
            int longitud = _random.Next(3, Math.Min(6, ordenadas.Count) + 1);
            int inicio = _random.Next(0, ordenadas.Count - longitud + 1);
            elegidas = ordenadas.Skip(inicio).Take(longitud).ToList();
        }

        bool precioPlano = _random.Next(2) == 0;
        List<ProductSizeDto> variantes = new List<ProductSizeDto>();

        foreach (SizeDto talla in elegidas)
        {
            decimal precio = precioPlano
                ? precioBase
                : Math.Round(precioBase * (decimal)(0.9 + _random.NextDouble() * 0.2), 2);

            int stock = _random.Next(100) < 15 ? 0 : _random.Next(1, 51);

            variantes.Add(new ProductSizeDto
            {
                SizeId = talla.Id,
                SizeName = talla.Name,
                Stock = stock,
                Sku = $"{skuPadre}-{talla.Name}",
                Price = precio
            });
        }

        return variantes;
    }

    private async Task<List<ProductFeatureDto>> ConstruirFeaturesAsync(
        Guid categoriaId, Plantilla plantilla, List<ProductFeatureDto> existentes,
        List<FeatureDto> features, List<FeatureOptionDto> opciones)
    {
        List<ProductFeatureDto> resultado = existentes.Select(f => new ProductFeatureDto
        {
            FeatureId = f.FeatureId,
            Value = f.Value,
            FeatureOptionId = f.FeatureOptionId,
            ChannelId = f.ChannelId
        }).ToList();

        HashSet<Guid> presentes = resultado.Select(f => f.FeatureId).ToHashSet();

        // El servicio ya resuelve la herencia acumulativa y deduplica.
        IEnumerable<CategoryFeaturesDto> obligatorias =
            await _catalogService.GetMandatoryFeaturesAsync(categoriaId);

        foreach (CategoryFeaturesDto obligatoria in obligatorias)
        {
            if (presentes.Contains(obligatoria.FeatureId)) continue;

            FeatureDto? maestro = features.FirstOrDefault(f => f.Id == obligatoria.FeatureId);
            if (maestro is null) continue;

            ProductFeatureDto nueva = new ProductFeatureDto { FeatureId = obligatoria.FeatureId };

            if (maestro.DataType == FeatureDataType.List)
            {
                List<FeatureOptionDto> candidatas = opciones
                    .Where(o => o.FeatureId == maestro.Id).ToList();

                if (string.Equals(maestro.Name, "Material", StringComparison.OrdinalIgnoreCase))
                {
                    List<FeatureOptionDto> coherentes = candidatas
                        .Where(o => plantilla.Materiales.Contains(o.Value, StringComparer.OrdinalIgnoreCase))
                        .ToList();
                    if (coherentes.Count > 0) candidatas = coherentes;
                }

                if (candidatas.Count > 0)
                {
                    nueva.FeatureOptionId = candidatas[_random.Next(candidatas.Count)].Id;
                }
            }
            else
            {
                nueva.Value = string.Equals(maestro.Name, "Voltaje", StringComparison.OrdinalIgnoreCase)
                    ? "220V"
                    : "Estándar";
            }

            resultado.Add(nueva);
            presentes.Add(obligatoria.FeatureId);
        }

        return resultado;
    }

    private void AsignarCanales(
        ProductDto producto, string sku,
        List<DataSourceDto> origenes, List<MarketplaceDto> marketplaces,
        SeedEnrichResultDto result)
    {
        // Regla de origen único: exactamente un DataSource.
        if (origenes.Count > 0)
        {
            producto.ProductDataSources = new List<ProductDataSourceDto>
            {
                new ProductDataSourceDto
                {
                    DataSourceId = origenes[_random.Next(origenes.Count)].Id,
                    ExternalCode = sku,
                    LastSyncedAt = null
                }
            };
            result.ProductChannelsCreated++;
        }

        int cuantos = _random.Next(0, 3);
        producto.ProductMarketplaces = marketplaces
            .OrderBy(_ => Guid.NewGuid())
            .Take(Math.Min(cuantos, marketplaces.Count))
            .Select(m => new ProductMarketplaceDto
            {
                MarketplaceId = m.Id,
                ExternalCode = sku,
                LastSyncedAt = null
            })
            .ToList();

        result.ProductChannelsCreated += producto.ProductMarketplaces.Count;
    }

    private static ProductDto MapearDetalle(ProductDetailDto d)
    {
        return new ProductDto
        {
            Id = d.Id,
            Sku = d.Sku,
            Name = d.Name,
            Description = d.Description,
            Price = d.Price,
            Stock = d.Stock,
            IsActive = d.IsActive,

            ColorIds = d.Colors.Select(c => c.Id).ToList(),
            CategoryIds = d.Categories.Select(c => c.Id).ToList(),

            ProductSizes = d.ProductSizes.Select(ps => new ProductSizeDto
            {
                ProductId = d.Id,
                SizeId = ps.SizeId,
                SizeName = ps.SizeName,
                Stock = ps.Stock,
                Sku = ps.Sku,
                Price = ps.Price
            }).ToList(),

            ProductDataSources = d.ProductDataSources.Select(x => new ProductDataSourceDto
            {
                ProductId = d.Id,
                DataSourceId = x.DataSourceId,
                ExternalCode = x.ExternalCode,
                LastSyncedAt = x.LastSyncedAt
            }).ToList(),

            ProductMarketplaces = d.ProductMarketplaces.Select(x => new ProductMarketplaceDto
            {
                ProductId = d.Id,
                MarketplaceId = x.MarketplaceId,
                ExternalCode = x.ExternalCode,
                LastSyncedAt = x.LastSyncedAt
            }).ToList(),

            ProductFeatures = d.ProductFeatures.Select(x => new ProductFeatureDto
            {
                Id = x.Id,
                ProductId = d.Id,
                FeatureId = x.FeatureId,
                Value = x.Value,
                FeatureOptionId = x.FeatureOptionId,
                ChannelId = x.ChannelId
            }).ToList(),

            ProductImages = d.ProductImages.Select(x => new ProductImageDto
            {
                Id = x.Id,
                ProductId = d.Id,
                StorageKey = x.StorageKey,
                Url = x.Url,
                AltText = x.AltText,
                Order = x.Order,
                IsPrimary = x.IsPrimary,
                Source = x.Source,
                ExternalId = x.ExternalId,
                CreatedAt = x.CreatedAt
            }).ToList()
        };
    }
}

public record SeedEnrichResultDto
{
    public int CategoriesCreated { get; set; }
    public int CategoriesReused { get; set; }
    public int CategoriesRenamed { get; set; }
    public int SizeGroupsCreated { get; set; }
    public int SizesCreated { get; set; }
    public int FeatureOptionsCreated { get; set; }
    public int ProductsCreated { get; set; }
    public int ProductsEnriched { get; set; }
    public int ProductsSkippedProtected { get; set; }
    public int ProductsSkippedWithSizes { get; set; }
    public int ProductsSkippedNoTemplate { get; set; }
    public int ProductSizesCreated { get; set; }
    public int ProductFeaturesCreated { get; set; }
    public int ProductChannelsCreated { get; set; }
    public int TotalTimeSeconds { get; set; }
    public List<string> Warnings { get; set; } = new List<string>();
}