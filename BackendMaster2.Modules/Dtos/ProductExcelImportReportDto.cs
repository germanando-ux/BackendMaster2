using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Dtos;

/// <summary>
/// Resumen que se envía al front al terminar una importación de productos desde Excel
/// para mostrar cuántos artículos se han creado y qué errores han ocurrido.
/// </summary>
public sealed record ProductExcelImportReportDto
{
    public Guid ImportId { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty; // "Completed", "CompletedWithErrors", "InvalidFormat"
    public int TotalSkus { get; init; }
    public int CreatedCount { get; init; }
    public int FailedCount { get; init; }
    public DateTime CompletedAtUtc { get; init; }
    public List<ImportRowErrorDto> Errors { get; init; } = [];
}


/// <summary>
/// Detalle de un error ocurrido al importar un producto o fila del Excel,
/// para indicar al usuario qué ha fallado y por qué.
/// </summary>
public sealed record ImportRowErrorDto
{
    public string Sku { get; init; } = string.Empty;
    public int? RowNumber { get; init; }
    public string Code { get; init; } = string.Empty; // "INVALID_FORMAT", "CATALOG_ERROR", "CREATE_ERROR"
    public string Message { get; init; } = string.Empty;
}