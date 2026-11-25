namespace BackendMaster2.Web.Models.Dtos;

public class CategoryNode
{
  
    public CategoryDto Category { get; set; } = null!;
    public int Level { get; set; }
    public bool IsExpanded { get; set; } = true;
    public List<CategoryNode> Children { get; set; } = new();
    public bool HasChildren => Children.Count > 0;
    public CategoryNode? Parent { get; set; }
  
}
