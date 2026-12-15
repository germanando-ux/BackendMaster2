# BACKLOG - BackendMaster2

> 📌 **Propósito**: plan y progreso (qué se hace y por dónde vamos).
> Los básicos del proyecto (arquitectura, dominio, convenciones) viven en `CONTEXTO.md`. No mezclar.

---

## 🗺️ Roadmap Estratégico Acordado

El desarrollo se ejecutará estrictamente en este orden, con estrategia **in crescendo** (de lo más simple y rápido a lo más complejo):

1. **Bloque 1: Cierre del PIM** (Seed jerárquico + Validación de obligatorias en backend con herencia + Imágenes: entidad + integración backend + Enriquecimiento de descripción con Qwen).
2. **Bloque 2: Infraestructura Asíncrona y Rendimiento** (Orden acordado: Redis caché → RabbitMQ + Excel → Hangfire → Shopify → WooCommerce).
3. **Bloque 3: Testing Ligero** (xUnit básico + Testcontainers, justo lo necesario para validar el Bloque 4).
4. **Bloque 4: Despliegue** (Docker Compose completo + CI/CD básico + README de alcance).
5. **Bloque 5: IA Avanzada** (Agente conversacional / MCP / RAG sobre el dominio actual).
6. **Complementario: Power Platform** (Fuera de los bloques principales, como extensión posterior al Bloque 2).

> ⚠️ **ALCANCE DEL PROYECTO**: BackendMaster2 es un **DEMOSTRADOR**, no un PIM operativo.
> No se implementan validaciones de frontend (la validación vive en backend).
> El README final debe declarar explícitamente lo que NO incluye (ver sección "📝 Notas para el README").

---

## 🧠 Decisiones Arquitectónicas Tomadas

### Stack de IA partido
- **Chat → Qwen**: `GenerateProductSearchIntent` (extracción de intención, temperatura 0) y `ProcessEnrichDescriptionAsync` (enriquecimiento de descripción con categoría jerárquica, features, colores y precio "desde").
- **Embeddings → Gemini**: `GenerateEmbeddingAsync` genera todos los vectores (descripción de producto, nombre de color y consultas de búsqueda).

### Regla de regeneración de embeddings
En `UpdateAsync`, el embedding del producto solo se regenera si cambió la `Description` o el `Embedding` es null. Mismo texto → mismo vector: editar precio/stock/tallas no consume cuota de IA.

### Búsqueda híbrida: filtros duros acoplados a variantes
Los filtros de precio, stock y tallas se aplican dentro de `.Any()` sobre `ProductSizes` para evitar falsos positivos con los campos residuales de `Product`. Las tallas se resuelven por nombre (no por ID) directamente en el repositorio con JOIN a `Sizes`.

### Descarte del cacheo de búsqueda inteligente
Texto libre único por usuario → ratio de acierto ~0. Reutilizar por similitud semántica obligaría a generar el embedding de la consulta (el coste que se quería evitar) y confundiría filtros duros distintos ("menos de 100" vs "menos de 50"). El trabajo caro de IA ya está cacheado en el lado de datos: `Product.Embedding` y `Color.Embedding` se calculan una vez al escribir.

### Enriquecimiento de descripción: precio "desde"
El prompt de Qwen recibe el precio mínimo de las variantes (`ProductSizes.Min(ps => ps.Price)`) en lugar del precio residual de `Product`, para que la IA genere copy comercial del tipo "Desde X €".

### Herencia acumulativa de características obligatorias
`ValidateProductAsync` sube por `ParentId` recogiendo las obligatorias de la categoría asignada + todos sus ancestros, deduplica por `FeatureId` y exige la unión. Implementado con `GetCategoryHierarchyAsync` (Include anidado, una sola consulta) + `DistinctBy` en `GetMandatoryFeatures`.
**Solo sube, nunca baja**: clasificar en un nodo ancho no impone las obligatorias de sus hijas.

### Asignación de productos a cualquier nivel de categoría
El producto puede clasificarse en cualquier nivel de la jerarquía (no solo hojas). La herencia de features hace seguro clasificar en cualquier nivel, y evita problemas de migración si se añaden hijas a un nodo con productos asignados.

### Jerarquía inmutable en la UI (`CategoryForm`)
El `ParentId` solo se asigna en el alta, vía QueryString (`parentId` + `parentPath` informativo de solo lectura). En edición no se puede modificar. El backend protege la profundidad máxima (3 niveles) en alta e impide modificar `ParentId` en edición.
**Consecuencia**: los bucles de jerarquía quedan imposibles por diseño (no se puede reparentar un nodo existente), sin necesidad de una guarda anti-bucle explícita.

### UI de árbol en Web (`Categories.razor`)
ViewModel propio `CategoryNode` con `Level`, `IsExpanded`, `HasChildren` y `Children`. Tabla única que renderiza solo los nodos visibles ya aplanados, con sangrado por CSS (`padding-left`). En búsquedas filtradas, los nodos huérfanos (sin su padre en el resultado) se muestran en nivel 0 para no perder contexto.

### Contrato del mensaje de importación (RabbitMQ) — 24/11/2026 (actualizado 10/12/2026)
Viajan **DTOs ya parseados** (`ProductExcelRowDto` dentro de `ProductExcelImportMessageDto` en `BackendMaster2.Modules.Dtos`, incluyendo `ImportId`, `SRConnectionId`, `FileName`, `RequestedAtUtc` y `Rows`). **Claim-check con MinIO queda como evolución** cuando exista storage real.

### Broker y worker dockerizados — 24/11/2026
RabbitMQ (con management UI) y el worker viven como contenedores en `compose.yaml`. El worker es un **proyecto independiente**, no un BackgroundService dentro de Api. Escalado con `docker compose up --scale`.

### Seed de enriquecimiento como endpoint separado — 24/11/2026
`SeedEnrichController` (`POST /api/seed/enrich-catalog`) convive con el `SeedController` original sin tocarlo. Idempotente por `Nombre + ParentId`; protege los SKU medidos a mano; **no toca `Description`** (cero coste de IA en el enriquecimiento).

### Granularidad del mensaje (RabbitMQ) — 26/11/2026
**Un Excel = un mensaje (por fichero).** Se descarta "por fila" para evitar el contador de lote (lógica pura que no aporta ni aprendizaje ni demostración). El paralelismo se demuestra cargando varios ficheros a la vez.
**Consecuencia asumida**: si el worker cae a mitad, se reentrega el fichero entero; el índice único de SKU lo hace seguro (el duplicado se detecta con `DuplicateResourceException` y se salta).

### Topología RabbitMQ — 26/11/2026
Exchange por defecto → `excel_import_queue` (durable, mensajes persistentes) → worker. **Tres colas**:
- `excel_import_queue`: trabajo; su desvío (DLX) apunta a fallidos.
- `excel_import_retry`: sala de espera, caduca a los **15 s** (TTL); su desvío apunta de vuelta a trabajo.
- `excel_import_dlq`: fallidos, quietos para inspección manual.

**Política**: un reintento con espera de 15 s; al segundo fallo, a fallidos. El "un reintento" sale del indicador de reentrega de RabbitMQ (sin contadores ni infraestructura extra). RabbitMQ no tiene "espera" nativa: se logra con la cola de espera que caduca y reenvía.

### Proyecto Worker — Modelo A — 26/11/2026
**`BackendMaster2.WorkerImportExcel`** (nombre específico: habrá también un `WorkerDummie`).
- **Modelo A**: referencia `Modules` + `Shared` y llama a `IProductService` directamente. La validación de negocio (herencia de obligatorias, `Clear()+Add()`, regeneración condicional) vive en `ProductService`, así que se aplica igual sin pasar por HTTP/JWT.
- **Dirección de dependencias**: Worker → Modules → Shared. El worker **no referencia Api**.
- **Plantilla Worker SDK**: es una app de consola con el *host genérico* ya montado (DI, configuración, logging, apagado limpio, `BackgroundService`). Se necesita porque el worker inyecta `IProductService`.
- **Propio `Program.cs`** (composition root). El registro de DI se duplica con Api → se extraerá un `AddModulesServices()` a Modules para que ambos lo llamen *(a decidir cuando toque)*.
- **Otra solución**: solo sería viable con Modelo B (cliente HTTP + DTOs espejo). Con Modelo A, misma solución por comodidad.

### Servicio genérico de RabbitMQ (`IRabbitMqService` / `RabbitMQService`) — 10/12/2026 (actualizado 14/12/2026)
Para evitar atomizar el proyecto con publicadores separados por cola/caso de uso, las llamadas a RabbitMQ se centralizan en `IRabbitMqService` / `RabbitMQService` (`BackendMaster2.Modules`), registrado como `Singleton` en `Api` con `RabbitMqSettings` limitado a los datos de conexión (`HostName`, `Port`, `UserName`, `Password`) y conexión compartida lazy mediante `SemaphoreSlim`. Concentra `ImportExcelQueueAsync` (cola `durable: true`, mensaje con `DeliveryModes.Persistent`) y, más adelante, las llamadas asociadas al *worker dummy*.

### Paralelización — 26/11/2026
**No está en el código, está en cuántas instancias se ejecutan.** `docker compose up --scale worker-import-excel=N`.
- **prefetch = 1** (con un Excel por mensaje, evita que un worker acapare varios ficheros y los procese de uno en uno mientras otros están libres).
- Para escalar, el servicio no puede tener `container_name` fijo ni puerto publicado fijo (el worker no expone puertos, así que no es problema).
- **1 broker, 1 cola, N workers.** RabbitMQ reparte entre los consumidores ya conectados; no arranca procesos.
- El worker **no guarda estado** (todo está en la cola y la BD) → escala por réplicas. Es el mismo concepto que sostiene Kubernetes.

### Fase 2 en dos pasos — 26/11/2026 (actualizado 27/11/2026)
1. **Importación real de artículos con RabbitMQ**: cola sencilla para crear productos desde Excel + worker service (`BackendMaster2.WorkerImportExcel`), evolucionando hacia el flujo completo endpoint → parseo en Modules → cola → worker.
2. **Cola de pruebas y WorkerDummie**: otra cola con una topología de dos colas y un *worker dummy* (lento / con errores para probar tiempos, reintentos y fallos sin depender aún de ficheros complejos), además de la prueba de humo con 2 contenedores reales.

---

## 🧭 Ruta de trabajo inmediata (actualizada 15/12/2026)

1. ~~**Caché de la búsqueda inteligente**~~ **Descartado**.
2. ~~**UI de Jerarquía de Categorías (`Categories.razor` + `CategoryForm.razor`)**~~ **Completado**.
3. ~~**`ProductForm` con selector en cascada para asignar productos a cualquier nivel**~~ **Completado**.
4. ~~**Seed de relaciones N:M**~~ **Completado**.
5. **Asincronía (Fase 2.2: RabbitMQ + Workers + Excel)** ⬅️ **EN CURSO**. Consumidor de RabbitMQ (`RabbitConsumerService`) implementado en `BackendMaster2.WorkerImportExcel` con `prefetch = 1`, `autoAck: false`, `IServiceScopeFactory` por lote, agrupación por SKU, resolución de catálogos, aislamiento de errores por SKU, informe final (`ProductExcelImportReportDto` / `ImportRowErrorDto` serializado a JSON vía `INotificationService.NotifyClientAsync`) y `BasicAckAsync` / `BasicNackAsync`. **Siguiente: pruebas con Postman y desarrollo de la página de carga en el frontend**.

---

## Pendientes técnicos detectados

- [ ] Paginación real de servidor en la API (skip/take) cuando los datos crezcan.
- [x] Creación de DTOs específicos para respuestas complejas (ej. `ProductSearchHybridDto`).
- [ ] Limpieza C10: borrar `NavMenu.razor` y su css huérfanos, css viejos de la plantilla, splash de arranque del index.html.
- [ ] Alta conjunta User+Person desde el front (formulario del perforador).
- [x] Validación de cliente con anotaciones + pintado de ProblemDetails del middleware en el front.
- [ ] **Deuda de mapeo**: aplicar filosofía híbrida a `ProductDetailDto` → `ProductDto` en el frontend (el mapeo manual campo a campo ya provocó un olvido con DataSources/Marketplaces).
- [x] **Bug de serialización de enums**: resuelto con fallback seguro en AutoMapper (`CatalogProfile`).
- [x] **Persistencia `FeatureOptionId`**: resuelto (se guardaba en el DTO pero no se copiaba a la entidad en Create/Update).
- [ ] **Campos residuales `Price`/`Stock` en `Product`**: eliminarlos de la entidad y calcularlos (suma de stocks de `ProductSizes`; precio mínimo de variante). Vinculado a la evolución a Variantes (SKU). *(Aportación de Germán)*.
- [ ] **Verificar `FindRefreshTokenByHashAsync`** *(detectado 24/11/2026)*: `ValidateRefreshTokenAsync` comprueba `storedToken.User?.IsActive != true`. Si el repositorio no hace `.Include(rt => rt.User)`, ese `?.` devuelve null y el refresh falla siempre **sin error claro**. Confirmar que el Include existe.
- [ ] **Usings muertos en `AuthService`** *(detectado 24/11/2026)*: `Microsoft.EntityFrameworkCore` y `BackendMaster2.Modules.Data` sin uso visible. Eliminar si no son necesarios (refuerzan visualmente que Api toca persistencia).
- [ ] **Comandos verificados en el README**: el "Arranque rápido" actual son pasos genéricos. Sustituir por los comandos reales (`dotnet ef database update`, ruta del seed, etc.) para que un entrevistador pueda ejecutarlo.
- [ ] **Round-trip de imágenes en el front** *(detectado 24/11/2026)*: tras añadir el `Include(ProductImages)` en `GetByIdAsync`, el `Clear()` de `UpdateAsync` **borra** imágenes si el DTO viene vacío. Hoy la tabla `ProductImages` está vacía (sin riesgo), pero hay que hacer la pestaña/round-trip **antes** de que el Excel o un conector escriban imágenes.
