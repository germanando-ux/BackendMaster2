using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Infraestructure.Settings;
using BackendMaster2.Modules.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using System;
using System.Collections.Generic;
using System.Text;

namespace BackendMaster2.Modules.Services;

/// <summary>
/// Servicio encargado de gestionar la conexión compartida con RabbitMQ para enviar mensajes
/// de forma ordenada y reutilizando la misma conexión de red durante la vida de la aplicación.
/// </summary>
public class RabbitMQService : IRabbitMqService
{
    private readonly RabbitMqSettings _settings;
    private readonly ILogger<RabbitMQService> _logger;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private IConnection? _connection;

    /// <summary>
    /// Prepara el servicio recibiendo los datos de conexión y el sistema de registro de mensajes.
    /// </summary>
    /// <param name="settings">Datos de conexión al servidor de mensajería (dirección, puerto y credenciales).</param>
    /// <param name="logger">Herramienta para guardar avisos e información de lo que ocurre en el servicio.</param>
    public RabbitMQService(IOptions<RabbitMqSettings> settings, ILogger<RabbitMQService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    /// <summary>
    /// Obtiene una conexión abierta con RabbitMQ; si aún no existe o se cerró, la crea
    /// asegurándose de que solo un proceso la abra a la vez.
    /// </summary>
    /// <param name="cancellationToken">Aviso para cancelar la espera si la aplicación se está cerrando.</param>
    /// <returns>Una conexión lista para abrir canales y enviar mensajes.</returns>
    private async Task<IConnection> GetOrCreateConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        //semáforo asíncrono para que solo un hilo pueda abrir la conexión a la vez, evitando errores de concurrencia.
        await _connectionLock.WaitAsync(cancellationToken);

        try
        {
            //volvemos a comprobar la conexión porque otro hilo pudo abrirla mientras esperábamos el semáforo.
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            ConnectionFactory factory = new()
            {
                HostName = _settings.HostName,
                Port = _settings.Port,
                UserName = _settings.UserName,
                Password = _settings.Password
            };

            _connection = await factory.CreateConnectionAsync(cancellationToken);
            _logger.LogInformation(
                "Conexión compartida a RabbitMQ abierta en {Host}:{Port}",
                _settings.HostName,
                _settings.Port);

            return _connection;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    /// <summary>
    /// Cierra y libera de forma ordenada la conexión con RabbitMQ y el control de turnos
    /// cuando el servicio se apaga.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.CloseAsync();
            await _connection.DisposeAsync();
        }

        _connectionLock.Dispose();
    }

    public Task ImportExcelQueueAsync(ProductExcelImportMessageDto message, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }
}
