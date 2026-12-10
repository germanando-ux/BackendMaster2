using FluentValidation;
using BackendMaster2.Shared.Domain;
using BackendMaster2.Modules.Dtos;

namespace BackendMaster2.Api.Validators;

/// <summary>
/// Validadores de los endpoints de Products.
/// Agrupados por cohesión: cambian juntos y UpdateColor reutiliza las reglas de CreateColor.
/// </summary>
public class CreateProductValidator : AbstractValidator<ProductDto>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.Sku)
            .NotEmpty().WithMessage("El SKU es obligatorio.")
            .MaximumLength(50).WithMessage("El SKU no puede exceder los 50 caracteres.")
            .Matches(@"^[A-Z0-9\-]+$").WithMessage("El SKU solo admite mayúsculas, números y guiones.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("El nombre es obligatorio.")
            .MaximumLength(200).WithMessage("El nombre no puede superar 200 caracteres.");

        RuleFor(x => x.Price)
            .GreaterThan(0).WithMessage("El precio debe ser mayor que cero.");

        RuleFor(x => x.Stock)
            .GreaterThanOrEqualTo(0).WithMessage("El stock no puede ser negativo.");
    }
}

public class UpdateProductValidator : CreateProductValidator
{
    public UpdateProductValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("El Id es obligatorio en una actualización.");
    }
}


/// <summary>
/// Validadores de los endpoints de Products.
/// Agrupados por cohesión: cambian juntos y UpdateColor reutiliza las reglas de CreateColor.
/// </summary>
public class ImportExcelRowsValidator : AbstractValidator<List<ProductExcelRowDto>>
{
    public ImportExcelRowsValidator()
    {
        RuleFor(x => x)
                 .NotEmpty().WithMessage("La lista de productos no puede estar vacía.");

        RuleForEach(x => x).ChildRules(row =>
        {
            row.RuleFor(r => r.Sku)
                .NotEmpty().WithMessage(r => $"Fila {r.RowNumber}: el SKU es obligatorio.")
                .MaximumLength(64).WithMessage(r => $"Fila {r.RowNumber}: el SKU no puede superar los 64 caracteres.");

            row.RuleFor(r => r.Name)
                .NotEmpty().WithMessage(r => $"Fila {r.RowNumber}: el nombre es obligatorio.")
                .MaximumLength(200).WithMessage(r => $"Fila {r.RowNumber}: el nombre no puede superar los 200 caracteres.");

            row.RuleFor(r => r.Description)
                .NotEmpty().WithMessage(r => $"Fila {r.RowNumber}: la descripción es obligatoria.")
                .MaximumLength(2000).WithMessage(r => $"Fila {r.RowNumber}: la descripción no puede superar los 2000 caracteres.");

            row.RuleFor(r => r.Category)
                .NotEmpty().WithMessage(r => $"Fila {r.RowNumber}: la categoría es obligatoria.")
                .MaximumLength(200).WithMessage(r => $"Fila {r.RowNumber}: la categoría no puede superar los 200 caracteres.");

            row.RuleFor(r => r.SizeGroup)
                .NotEmpty().WithMessage(r => $"Fila {r.RowNumber}: el grupo de tallas es obligatorio.")
                .MaximumLength(100).WithMessage(r => $"Fila {r.RowNumber}: el grupo de tallas no puede superar los 100 caracteres.");

            row.RuleFor(r => r.Size)
                .NotEmpty().WithMessage(r => $"Fila {r.RowNumber}: la talla es obligatoria.")
                .MaximumLength(50).WithMessage(r => $"Fila {r.RowNumber}: la talla no puede superar los 50 caracteres.");

            row.RuleFor(r => r.Price)
                .GreaterThan(0).WithMessage(r => $"Fila {r.RowNumber}: el precio debe ser mayor que 0.");

            row.RuleFor(r => r.Stock)
                .GreaterThanOrEqualTo(0).WithMessage(r => $"Fila {r.RowNumber}: el stock no puede ser negativo.");

            row.RuleFor(r => r.ImageUrl)
                .Must(BeValidHttpUrl)
                .When(r => !string.IsNullOrWhiteSpace(r.ImageUrl))
                .WithMessage(r => $"Fila {r.RowNumber}: la URL de imagen no es válida.");
        });

        RuleFor(x => x)
            .Must(NotHaveDuplicateVariants)
            .WithMessage("Existen filas duplicadas con la misma combinación de SKU, grupo de tallas y talla.");
    }

    private static bool BeValidHttpUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
    }

    private static bool NotHaveDuplicateVariants(List<ProductExcelRowDto> rows)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var key = $"{row.Sku.Trim()}|{row.SizeGroup.Trim()}|{row.Size.Trim()}";
            if (!seen.Add(key))
                return false;
        }

        return true;
    }
}
}       


