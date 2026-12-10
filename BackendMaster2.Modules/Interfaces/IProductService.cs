using BackendMaster2.Modules.Dtos;
using BackendMaster2.Shared.Common;
using BackendMaster2.Shared.Domain;
using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Interfaces
{
    /// <summary>
    /// Casos de uso del módulo: devuelven datos reales.
    /// Los fallos de negocio viajan como excepciones de dominio.
    /// </summary>
    public interface IProductService
    {
        Task<IEnumerable<ProductDto>> GetAllProductsAsync(BaseQueryDto query);
        Task<ProductDetailDto> GetByIdAsync(Guid id);
        Task<ProductDto> CreateAsync(ProductDto product);
        Task<ProductDto> UpdateAsync(ProductDto product);
        Task DeleteAsync(Guid id);

        /// <summary>
        /// LLama al servicio de chat de IA para traducir la consulta del usuario a un JSON con la intención de búsqueda de producto.
        /// Convierte en vectores la consulta de texto y la de color
        /// Llama al repositorio para hacer la búsqueda híbrida.
        /// </summary>
        /// <param name="query"></param>
        /// <returns></returns>
        Task ProcessEnrichDescriptionAsync(EnrichDescriptionRequestDto dto, CancellationToken cancellationToken = default);
        Task<IEnumerable<ProductSearchHybridDto>> GetAllProductsHybridSearchAsync(string query, CancellationToken cancellationToken = default);

        /// <summary>
        /// Lanza un proceso de alta de productos en un worker en una cola a partir de datos de una excell que ya llega en parseada en un dto de front
        /// </summary>
        /// <param name="srConnectionId"></param>
        /// <param name="fileName"></param>
        /// <param name="products"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        Task<ProductExcelImportMessageDto> ImportExcelRowsAsync(string srConnectionId,string fileName, List<ProductExcelRowDto> products, CancellationToken cancellationToken = default);
    }
}
