using BackendMaster2.Modules.Dtos;
using BackendMaster2.Shared.Domain;
using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Interfaces;

public interface ICatalogRepository
{
    //colores
    Task CreateColorAsync(Color newColor);
    Task DeleteColorAsync(Guid id);
    Task<IEnumerable<Color>> GetAllColorsAsync(BaseQueryDto query);
    Task<Color> GetColorByIdAsync(Guid id);
    Task<Color> UpdateColorAsync(Color existing);

    //categorías
    Task<IEnumerable<Category>> GetAllCategoriesAsync(BaseQueryDto query);
    Task<Category?> GetCategoryByIdAsync(Guid id);
    Task CreateCategoryAsync(Category category);
    Task<Category> UpdateCategoryAsync(Category category);
    Task DeleteCategoryAsync(Guid id);
    /// <summary>
    /// Recupera las características obligatorias de una jerarquía de categorías
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    Task<IEnumerable<CategoryFeaturesDto>> GetMandatoryFeatures(Guid id);

    /// <summary>
    /// Obtiene las categorías padre por medio de la navegación de category y las convierte en una lista
    /// </summary>
    /// <param name="categoryId"></param>
    /// <returns></returns>
    Task<List<Category>> GetCategoryHierarchyAsync(Guid categoryId);

    // ----- SIZE GROUPS -----
    Task<IEnumerable<SizeGroup>> GetAllSizeGroupsAsync(BaseQueryDto query);
    Task<SizeGroup?> GetSizeGroupByIdAsync(Guid id);
    Task CreateSizeGroupAsync(SizeGroup sizeGroup);
    Task UpdateSizeGroupAsync(SizeGroup sizeGroup);
    Task DeleteSizeGroupAsync(Guid id);

    // ----- SIZES -----
    Task<IEnumerable<Size>> GetAllSizesAsync(BaseQueryDto query);
    Task<Size?> GetSizeByIdAsync(Guid id);
    Task CreateSizeAsync(Size size);
    Task UpdateSizeAsync(Size size);
    Task DeleteSizeAsync(Guid id);

    // FEATURES 
    Task CreateFeatureAsync(Feature feature);
    Task DeleteFeatureAsync(Guid id);
    Task<IEnumerable<Feature>> GetAllFeaturesAsync(BaseQueryDto query);
    Task<Feature?> GetFeatureByIdAsync(Guid id);
    Task UpdateFeatureAsync(Feature feature);

    // FEATURE OPTIONS 
    Task CreateFeatureOptionAsync(FeatureOption featureOption);
    Task DeleteFeatureOptionAsync(Guid id);
    Task<IEnumerable<FeatureOption>> GetAllFeatureOptionsAsync(BaseQueryDto query);
    Task<FeatureOption?> GetFeatureOptionByIdAsync(Guid id);
    Task UpdateFeatureOptionAsync(FeatureOption featureOption);    
}
