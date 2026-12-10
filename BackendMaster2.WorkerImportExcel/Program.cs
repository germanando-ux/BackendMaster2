using BackendMaster2.WorkerImportExcel;
using BackendMaster2.WorkerImportExcel.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BackendMaster2.WorkerImportExcel;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);


        //Configuración de RabbitMQ
        builder.Services.Configure<RabbitMqSettings>(builder.Configuration.GetSection("RabbitMq"));
        //Esto es lo que convierte el programa en un worker que se queda vivo
        builder.Services.AddHostedService<RabbitConsumerService>();

        var host = builder.Build();
        host.Run();
    }
}
