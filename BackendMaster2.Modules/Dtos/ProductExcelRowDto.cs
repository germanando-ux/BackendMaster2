using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Dtos;

public sealed record ProductExcelRowDto
{
    public int RowNumber { get; init; }
    public string Sku { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public string Category { get; init; } = string.Empty;
    public string SizeGroup { get; init; } = string.Empty;
    public string Size { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public int Stock { get; init; }
    public List<string> Colors { get; init; } = [];
    public string? ImageUrl { get; init; }
    public Dictionary<string, string> Features { get; init; } = [];
    public string SRConnectionId { get; init; } = string.Empty;


}
