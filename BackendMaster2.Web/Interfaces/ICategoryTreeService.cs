using BackendMaster2.Web.Models.Dtos;

namespace BackendMaster2.Web.Interfaces;

public interface ICategoryTreeService
{
    /// <summary>
    /// Convierte la tabla de categorías en una CategoryNode jerárquica de tres niveles
    /// </summary>
    /// <param name="flatCategories"></param>
    /// <returns></returns>
    List<CategoryNode> BuildTree(List<CategoryDto> flatCategories);
}
