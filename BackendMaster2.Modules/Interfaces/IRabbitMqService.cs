using BackendMaster2.Modules.Dtos;
using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Interfaces;
/// <summary>
/// Clase que se encarga de las llamadas a RabbitMQ
/// </summary>
public interface IRabbitMqService
{
    Task ImportExcelQueueAsync(ProductExcelImportMessageDto message, CancellationToken cancellationToken);
}
