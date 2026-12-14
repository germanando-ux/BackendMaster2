using BackendMaster2.Modules.Dtos;
using BackendMaster2.Modules.Infraestructure.Settings;
using BackendMaster2.Modules.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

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
    private const string ExcelImportQueue = "excel_import_queue";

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

    /// <summary>
    /// Publica un mensaje de importación de Excel en la cola de trabajo.
    /// Reutiliza la conexión compartida, abre un canal, asegura que la cola exista
    /// y envía el DTO serializado en JSON para que un worker lo procese después.
    /// </summary>
    /// <param name="message">Datos ya parseados del Excel que se quieren importar.</param>
    /// <param name="cancellationToken">Aviso para cancelar el envío si la aplicación se cierra.</param>
    public async Task ImportExcelQueueAsync(ProductExcelImportMessageDto message, CancellationToken cancellationToken)
    {

        //Crea una conexión de RabbitMQ si no existe
        IConnection connection = await GetOrCreateConnectionAsync(cancellationToken);
        //Abre un canal para enviar mensajes a RabbitMQ. Cada canal es independiente y puede ser usado por varios hilos.
        await using IChannel channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        // Declaramos la cola de trabajo. Es idempotente: si ya existe con los mismos
        // ajustes no hace nada, así productor y consumidor pueden declararla sin pisarse.
        await channel.QueueDeclareAsync(
            queue: ExcelImportQueue,
            durable: true,        // la definición de la cola sobrevive a reinicios del broker
            exclusive: false,     // no es privada de esta conexión; otras réplicas podrán consumirla
            autoDelete: false,    // no se borra cuando el último consumidor se desconecta
            arguments: null,      // sin extras por ahora; el TTL y el dead-letter llegarán con el worker dummy
            cancellationToken: cancellationToken);

        // Convertimos el DTO a JSON y luego a bytes: por la red solo viajan bytes.
        byte[] body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));

        // Marcamos el mensaje como persistente: se escribe a disco y sobrevive
        // a un reinicio del broker. Sin esto, un mensaje encolado se perdería al reiniciar.
        BasicProperties properties = new()
        {
            DeliveryMode = DeliveryModes.Persistent
        };

        // Publicamos contra el exchange por defecto (""), que entrega el mensaje
        // directamente a la cola cuyo nombre coincida con la routing key.
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: ExcelImportQueue,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);

        _logger.LogInformation("Mensaje de importación publicado en {Queue}.", ExcelImportQueue);
    }
}
