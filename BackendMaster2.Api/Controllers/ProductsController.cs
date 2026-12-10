using BackendMaster2.Api.Validators;
using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Interfaces;
using BackendMaster2.Modules.Services;
using BackendMaster2.Shared.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendMaster2.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly CreateProductValidator _createValidator;
    private readonly UpdateProductValidator _updateValidator;
    private readonly ImportExcelRowsValidator _importExcelValidator;    

    // El controller solo conoce el CONTRATO del service.
    public ProductsController(IProductService productService, CreateProductValidator createValidator, UpdateProductValidator updateValidator, ImportExcelRowsValidator importExcelValidator )
    {
        _productService = productService;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _importExcelValidator = importExcelValidator;
    }
    [Authorize]
    [HttpGet("GetAllProducts")]
    public async Task<ActionResult<IEnumerable<ProductDto>>> GetAllProducts([FromQuery] BaseQueryDto query)
    {
        var products = await _productService.GetAllProductsAsync(query);
        return Ok(products);
    }
    [Authorize]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductDto>> GetById(Guid id)
    {
        var product = await _productService.GetByIdAsync(id);
        return Ok(product);
    }
    [Authorize]
    [HttpPost]
    public async Task<ActionResult<ProductDto>> Create(ProductDto product)
    {
        await _createValidator.ValidateAndThrowAsync(product);

        var created = await _productService.CreateAsync(product);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }


    [Authorize]
    [HttpPost]
    public async Task<ActionResult<ProductDto>> ImportExcelRows(string SRConnectionId, string FileName, List<ProductExcelRowDto> products, CancellationToken cancellationToken)
    {
        await _importExcelValidator.ValidateAndThrowAsync(products);

        var created = await _productService.ImportExcelRowsAsync(SRConnectionId, FileName, products, cancellationToken);

        return StatusCode(202, "\"Description enrichment process started\"");
        
    }

    [Authorize]
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ProductDto>> Update(Guid id, ProductDto product)
    {

        await _updateValidator.ValidateAndThrowAsync(product);
        var updated = await _productService.UpdateAsync(product);
        return Ok(updated);
    }
    [Authorize]
    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> Delete(Guid id)
    {
        await _productService.DeleteAsync(id);
        return NoContent();
    }

    [Authorize]
    [HttpPost("EnrichDescription")]
    public async Task<ActionResult<string>> EnrichDescription([FromBody] EnrichDescriptionRequestDto dto, CancellationToken cancellationToken)
    {
        // Lanzamos en segundo plano para no bloquear la respuesta HTTP
        _ = Task.Run(async () =>
        {
            await _productService.ProcessEnrichDescriptionAsync(dto, CancellationToken.None);
        }, cancellationToken);

        // Devolvemos 202 Accepted indicando que el procesamiento ha comenzado
        // y que la respuesta final llegará vía SignalR al SRConnectionId indicado.
        //return Accepted("El proceso de enriquecimiento ha sido iniciado. Se notificará por SignalR al finalizar.");
        return StatusCode(202, "\"Description enrichment process started\"");

    }

    [Authorize]
    [HttpGet("GetAllProductsHybridSearch")]
    public async Task<ActionResult<IEnumerable<ProductSearchHybridDto>>> GetAllProductsHybridSearch(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return BadRequest("La consulta no puede estar vacía.");
        }

        IEnumerable<ProductSearchHybridDto> products = await _productService.GetAllProductsHybridSearchAsync(query, cancellationToken);
        return Ok(products);
    }

    //[Authorize]
    //[HttpGet("GetProductDetails")]
    //public async Task<ActionResult<ProductDetailDto>> GetProductDetails(Guid id)
    //{
    //    var productDetails = await _productService.GetProductDetailsAsync(id);
    //    return Ok(productDetails);
    //}

    /// <summary>ENDPOINT TEMPORAL DE PRUEBA: borrar después de probar el catch (JsonException).</summary>
    [AllowAnonymous]
    [HttpGet("error-plano")]
    public ActionResult ErrorPlano()
    {
        Response.StatusCode = 500;
        return Content("esto no es JSON", "text/plain");
    }
}
   
