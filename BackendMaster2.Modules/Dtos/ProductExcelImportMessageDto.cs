using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Dtos;

public sealed record ProductExcelImportMessageDto
{
    public Guid ImportId { get; init; } = Guid.NewGuid();
    public string SRConnectionId { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; } = DateTime.UtcNow;
    public List<ProductExcelRowDto> Rows { get; init; } = [];
}
