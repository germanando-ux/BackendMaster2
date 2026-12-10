using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Interfaces;
using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Services;

public class RabbitMQService : IRabbitMqService
{
    public Task ImportExcelQueueAsync(ProductExcelImportMessageDto message, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }
}
