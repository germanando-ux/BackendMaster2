using BackendMaster2.Web.Interfaces;
using BackendMaster2.Web.Models.Dtos;

namespace BackendMaster2.Web.Services;

public class CategoryTreeService: ICategoryTreeService
{
    /// <summary>
    /// Construye un árbol de categorías a partir de una lista plana.
    /// </summary>
    /// <param name="flatCategories"></param>
    public List<CategoryNode> BuildTree(List<CategoryDto> flatCategories)
    {
        Dictionary<Guid, CategoryNode> nodeMap = flatCategories.ToDictionary(
            c => c.Id,
            c => new CategoryNode { Category = c }
        );



        List<CategoryNode> roots = new();

        foreach (CategoryDto dto in flatCategories)
        {
            CategoryNode currentNode = nodeMap[dto.Id];

            //Construimos las relaciones padre e hijos
            if (dto.ParentId.HasValue && nodeMap.TryGetValue(dto.ParentId.Value, out CategoryNode? parentNode))
            {
                currentNode.Parent = parentNode;
                parentNode.Children.Add(currentNode);
            }
            else
            {
                roots.Add(currentNode);
            }
        }

        AssignLevels(roots, 0);
        return roots;
    }

    private void AssignLevels(List<CategoryNode> nodes, int currentLevel)
    {
        foreach (CategoryNode node in nodes)
        {
            node.Level = currentLevel;
            if (node.HasChildren)
            {
                AssignLevels(node.Children, currentLevel + 1);
            }
        }
    }

}
