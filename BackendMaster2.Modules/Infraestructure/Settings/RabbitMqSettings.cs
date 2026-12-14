using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Infraestructure.Settings;

/// <summary>
/// Clase de configuración de RabbitMq
/// </summary>
public class RabbitMqSettings
{
    public const string SectionName = "RabbitMq";
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}
