using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.WorkerImportExcel.Infrastructure.Settings;

public class RabbitMqSettings
{
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "bm2";
    public string Password { get; set; } = "bm2_pass_2026";
}