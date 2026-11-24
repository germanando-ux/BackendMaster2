using BackendMaster2.Modules.Data;
using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Interfaces;
using BackendMaster2.Shared.Common;
using BackendMaster2.Shared.Domain;
using BackendMaster2.Shared.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.SemanticKernel;
using System.Linq.Dynamic.Core;
using System.Reflection;

namespace BackendMaster2.Modules.Repository;

public class CatalogRepository : ICatalogRepository
{
    private readonly AppDbContext _context;

    // HashSet para validación segura de Dynamic LINQ
    private static readonly HashSet<string> AllowedColorSortColumns = GetAllowedSortColumns<Color>();
    private static readonly HashSet<string> AllowedCategorySortColumns = GetAllowedSortColumns<Category>();
    private static readonly HashSet<string> AllowedSizeSortColumns = GetAllowedSortColumns<Size>();
    private static readonly HashSet<string> AllowedSizeGroupSortColumns = GetAllowedSortColumns<SizeGroup>();
    private static readonly HashSet<string> AllowedFeatureSortColumns = GetAllowedSortColumns<Feature>();
    private static readonly HashSet<string> AllowedFeatureOptionSortColumns = GetAllowedSortColumns<FeatureOption>();


    public CatalogRepository(AppDbContext context)
    {
        _context = context;
    }

    //COLORES

    public async Task CreateColorAsync(Color color)
    {
        await _context.Color.AddAsync(color);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteColorAsync(Guid id)
    {
        var color = await GetColorByIdAsync(id);
        if (color != null)
        {
            _context.Color.Remove(color);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IEnumerable<Color>> GetAllColorsAsync(BaseQueryDto query)
    {


        IQueryable<Color> colorsQuery = _context.Color.AsQueryable();

        //Si tiene para filtrar y está entre las columnas de la tabla
        if (!string.IsNullOrWhiteSpace(query.SearchTerm) && !string.IsNullOrWhiteSpace(query.SearchBy) && AllowedColorSortColumns.Contains(query.SearchBy))
        {
            colorsQuery = colorsQuery.Where($"{query.SearchBy}.ToLower().Contains(@0)", query.SearchTerm.ToLower());
        }
        if (query.IsActive.HasValue)
        {
            colorsQuery = colorsQuery.Where(p => p.IsActive == query.IsActive.Value);
        }
        if (!string.IsNullOrEmpty(query.SortBy) && AllowedColorSortColumns.Contains(query.SortBy))
        {
            // Si pasa el filtro, es 100% seguro usar Dynamic.Core
            string direction = query.SortAscending ? "ascending" : "descending";
            colorsQuery = colorsQuery.OrderBy($"{query.SortBy} {direction}");
        }
        else
        {
            // Si viene vacío, o intentaron inyectar una propiedad de navegación/no existente
            colorsQuery = colorsQuery.OrderBy(p => p.Name); // Orden por defecto
        }

        return await colorsQuery.ToListAsync();
    }

    public async Task<Color?> GetColorByIdAsync(Guid id)
    {
        return await _context.Color.FindAsync(id) ?? throw new NotFoundException($"Color no encontrado");
    }

    public async Task<Color> UpdateColorAsync(Color color)
    {
        _context.Color.Update(color);
        await _context.SaveChangesAsync();
        return color;
    }

    //CATEGORÍAS
    public async Task CreateCategoryAsync(Category category)
    {
        await _context.Categories.AddAsync(category);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteCategoryAsync(Guid id)
    {
        var category = await GetCategoryByIdAsync(id);
        if (category != null)
        {
            _context.Categories.Remove(category);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IEnumerable<Category>> GetAllCategoriesAsync(BaseQueryDto query)
    {
        IQueryable<Category> categoriesQuery = 
            _context.Categories.AsQueryable()
            .Include(c => c.CategoryFeatures)
            .ThenInclude(cf => cf.Feature);

        if (!string.IsNullOrWhiteSpace(query.SearchTerm) && !string.IsNullOrWhiteSpace(query.SearchBy) && AllowedCategorySortColumns.Contains(query.SearchBy))
        {
            categoriesQuery = categoriesQuery.Where($"{query.SearchBy}.ToLower().Contains(@0)", query.SearchTerm.ToLower());
        }

        if (query.IsActive.HasValue)
        {
            categoriesQuery = categoriesQuery.Where(c => c.IsActive == query.IsActive.Value);
        }

        if (!string.IsNullOrEmpty(query.SortBy) && AllowedCategorySortColumns.Contains(query.SortBy))
        {
            string direction = query.SortAscending ? "ascending" : "descending";
            categoriesQuery = categoriesQuery.OrderBy($"{query.SortBy} {direction}");
        }
        else
        {
            categoriesQuery = categoriesQuery.OrderBy(c => c.Name);
        }

        return await categoriesQuery.ToListAsync();
    }

    public async Task<Category?> GetCategoryByIdAsync(Guid id)
    {
        return await _context.Categories
                    .Include(c => c.CategoryFeatures)
                    .ThenInclude(cf => cf.Feature)
                    .FirstOrDefaultAsync(c => c.Id == id);
    }


    public async Task<Category> UpdateCategoryAsync(Category category)
    {
        _context.Categories.Update(category);
        await _context.SaveChangesAsync();
        return category;
    }

    /// <summary>
    /// Recupera las características obligatorias de una jerarquía de categorías
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public async Task<IEnumerable<CategoryFeaturesDto>> GetMandatoryFeatures(Guid id)
    {
        var categoriesHierarchy = await GetCategoryHierarchyAsync(id);
        var categoryIds = categoriesHierarchy.Select(c => c.Id).ToList();

        return await _context.CategoryFeatures
        .Where(cf => categoryIds.Contains(cf.CategoryId) && cf.IsRequired)
        .GroupBy(cf => new
        {
            cf.FeatureId,
            FeatureName = cf.Feature.Name,
            cf.IsRequired
        })
        .Select(g => new CategoryFeaturesDto
        {
            FeatureId = g.Key.FeatureId,
            FeatureName = g.Key.FeatureName,
            IsRequired = g.Key.IsRequired
        })
        .ToListAsync();

    }


    /// <summary>
    /// Obtiene las categorías padre por medio de la navegación de category y las convierte en una lista
    /// </summary>
    /// <param name="categoryId"></param>
    /// <returns></returns>
    private async Task<List<Category>> GetCategoryHierarchyAsync(Guid categoryId)
    {
        // Una sola consulta con 2 LEFT JOINs para traer categoría, padre y abuelo
        var category = await _context.Categories
            .Include(c => c.Parent)
                .ThenInclude(p => p.Parent)
            .FirstOrDefaultAsync(c => c.Id == categoryId);

        if (category == null) return new List<Category>();

        var hierarchy = new List<Category> { category };

        if (category.Parent != null)
        {
            hierarchy.Add(category.Parent);
            if (category.Parent.Parent != null)
            {
                hierarchy.Add(category.Parent.Parent);
            }
        }

        return hierarchy;
    }


    // ----- SIZE GROUPS -----


    public async Task CreateSizeGroupAsync(SizeGroup sizeGroup)
    {
        await _context.SizeGroups.AddAsync(sizeGroup);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteSizeGroupAsync(Guid id)
    {
        var sizeGroup = await GetSizeGroupByIdAsync(id);
        if (sizeGroup != null)
        {
            _context.SizeGroups.Remove(sizeGroup);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IEnumerable<SizeGroup>> GetAllSizeGroupsAsync(BaseQueryDto query)
    {
        IQueryable<SizeGroup> sizeGroupsQuery = _context.SizeGroups.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm) && !string.IsNullOrWhiteSpace(query.SearchBy) && AllowedSizeGroupSortColumns.Contains(query.SearchBy))
        {
            sizeGroupsQuery = sizeGroupsQuery.Where($"{query.SearchBy}.ToLower().Contains(@0)", query.SearchTerm.ToLower());
        }

        if (query.IsActive.HasValue)
        {
            sizeGroupsQuery = sizeGroupsQuery.Where(sg => sg.IsActive == query.IsActive.Value);
        }

        if (!string.IsNullOrEmpty(query.SortBy) && AllowedSizeGroupSortColumns.Contains(query.SortBy))
        {
            string direction = query.SortAscending ? "ascending" : "descending";
            sizeGroupsQuery = sizeGroupsQuery.OrderBy($"{query.SortBy} {direction}");
        }
        else
        {
            sizeGroupsQuery = sizeGroupsQuery.OrderBy(sg => sg.Name);
        }

        return await sizeGroupsQuery.ToListAsync();
    }

    public async Task<SizeGroup?> GetSizeGroupByIdAsync(Guid id)
    {
        return await _context.SizeGroups.FindAsync(id);
    }

    public async Task UpdateSizeGroupAsync(SizeGroup sizeGroup)
    {
        _context.SizeGroups.Update(sizeGroup);
        await _context.SaveChangesAsync();
    }

    // ----- SIZES -----


    public async Task CreateSizeAsync(Size size)
    {
        await _context.Sizes.AddAsync(size);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteSizeAsync(Guid id)
    {
        var size = await GetSizeByIdAsync(id);
        if (size != null)
        {
            _context.Sizes.Remove(size);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IEnumerable<Size>> GetAllSizesAsync(BaseQueryDto query)
    {
        IQueryable<Size> sizesQuery = _context.Sizes
                                      .Include(s => s.SizeGroup)
                                      .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm) && !string.IsNullOrWhiteSpace(query.SearchBy) && AllowedSizeSortColumns.Contains(query.SearchBy))
        {
            sizesQuery = sizesQuery.Where($"{query.SearchBy}.ToLower().Contains(@0)", query.SearchTerm.ToLower());
        }

        if (query.IsActive.HasValue)
        {
            sizesQuery = sizesQuery.Where(s => s.IsActive == query.IsActive.Value);
        }

        if (!string.IsNullOrEmpty(query.SortBy) && AllowedSizeSortColumns.Contains(query.SortBy))
        {
            string direction = query.SortAscending ? "ascending" : "descending";
            sizesQuery = sizesQuery.OrderBy($"{query.SortBy} {direction}");
        }
        else
        {
            sizesQuery = sizesQuery.OrderBy(s => s.Name);
        }

        return await sizesQuery.ToListAsync();
    }

    public async Task<Size?> GetSizeByIdAsync(Guid id)
    {
        return await _context.Sizes.FindAsync(id);
    }

    public async Task UpdateSizeAsync(Size size)
    {
        _context.Sizes.Update(size);
        await _context.SaveChangesAsync();
    }


    // ----- FEATURES -----


    public async Task CreateFeatureAsync(Feature feature)
    {
        await _context.Features.AddAsync(feature);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteFeatureAsync(Guid id)
    {
        var feature = await GetFeatureByIdAsync(id);
        if (feature != null)
        {
            _context.Features.Remove(feature);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IEnumerable<Feature>> GetAllFeaturesAsync(BaseQueryDto query)
    {
        IQueryable<Feature> featuresQuery = _context.Features.Include(o => o.FeatureOptions).AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm) && !string.IsNullOrWhiteSpace(query.SearchBy) && AllowedFeatureSortColumns.Contains(query.SearchBy))
        {
            featuresQuery = featuresQuery.Where($"{query.SearchBy}.ToLower().Contains(@0)", query.SearchTerm.ToLower());
        }

        //if (query.IsActive.HasValue)
        //{
        //    featuresQuery = featuresQuery.Where(f => f.IsActive == query.IsActive.Value);
        //}

        if (!string.IsNullOrEmpty(query.SortBy) && AllowedFeatureSortColumns.Contains(query.SortBy))
        {
            string direction = query.SortAscending ? "ascending" : "descending";
            featuresQuery = featuresQuery.OrderBy($"{query.SortBy} {direction}");
        }
        else
        {
            featuresQuery = featuresQuery.OrderBy(f => f.Name);
        }

        return await featuresQuery.ToListAsync();
    }

    public async Task<Feature?> GetFeatureByIdAsync(Guid id)
    {
        return await _context.Features
            .Include(f => f.FeatureOptions) 
            .FirstOrDefaultAsync(f => f.Id == id);
    }

    public async Task UpdateFeatureAsync(Feature feature)
    {
        _context.Features.Update(feature);
        await _context.SaveChangesAsync();
    }


    // ----- FEATURES OPTIONS -----
    //Son características de tipo "select" o "multiselect", que tienen opciones predefinidas (ej: Color, Talle, Material, etc.)


    public async Task CreateFeatureOptionAsync(FeatureOption featureOption)
    {
        await _context.FeatureOptions.AddAsync(featureOption);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteFeatureOptionAsync(Guid id)
    {
        var featureOption = await GetFeatureOptionByIdAsync(id);
        if (featureOption != null)
        {
            _context.FeatureOptions.Remove(featureOption);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IEnumerable<FeatureOption>> GetAllFeatureOptionsAsync(BaseQueryDto query)
    {
        IQueryable<FeatureOption> featureOptionsQuery = _context.FeatureOptions.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm) && !string.IsNullOrWhiteSpace(query.SearchBy) && AllowedFeatureOptionSortColumns.Contains(query.SearchBy))
        {
            featureOptionsQuery = featureOptionsQuery.Where($"{query.SearchBy}.ToLower().Contains(@0)", query.SearchTerm.ToLower());
        }

        //if (query.IsActive.HasValue)
        //{
        //    featureOptionsQuery = featureOptionsQuery.Where(f => f.IsActive == query.IsActive.Value);
        //}

        if (!string.IsNullOrEmpty(query.SortBy) && AllowedFeatureOptionSortColumns.Contains(query.SortBy))
        {
            string direction = query.SortAscending ? "ascending" : "descending";
            featureOptionsQuery = featureOptionsQuery.OrderBy($"{query.SortBy} {direction}");
        }
        else
        {
            featureOptionsQuery = featureOptionsQuery.OrderBy(f => f.Value);
        }

        return await featureOptionsQuery.ToListAsync();
    }

    public async Task<FeatureOption?> GetFeatureOptionByIdAsync(Guid id)
    {
        return await _context.FeatureOptions.FindAsync(id);
    }

    public async Task UpdateFeatureOptionAsync(FeatureOption featureOption)
    {
        _context.FeatureOptions.Update(featureOption);
        await _context.SaveChangesAsync();
    }

    //METODOS PRIVADOS

    /// <summary>
    /// obtenemos la lista de propiedades públicas de la clase de dominio que se le pase que son de tipo simple (string, int, etc.)
    /// y las guardamos en un HashSet para validación rápida, es estática y se calcula una sola vez al inicio de la aplicación
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    private static HashSet<string> GetAllowedSortColumns<T>()
    {
        var result = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => TypeValidationExtensions.IsSimpleType(p.PropertyType))
        .Select(p => p.Name)
        .ToHashSet(StringComparer.OrdinalIgnoreCase); ;

        return result;
    }


}
