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

## 📐 Principios Arquitectónicos (Instrucciones Permanentes)

1. **Api es delgada**: solo HTTP, JWT y delega.
2. **Modules contiene**: lógica, DTOs, interfaces y config externa (QwenSettings, AiService).
3. **Excepción de seguridad transversal**: `JwtSettings` y `AuthService` van en Api (`Infrastructure/Settings` y `Infrastructure/Services`).
   ⚠️ **Consecuencia asumida y documentada**: `AuthService` inyecta `IUserRepository` (Modules.Auth) y devuelve entidades `User`. Es la única excepción a "Api no habla con persistencia". Deuda registrada en "🏛️ Arquitectura y Evolución".
4. **Web es independiente**: no comparte código ni referencias con Api/Modules (DTOs espejo manual).
5. **Mapeo híbrido**: AutoMapper SOLO para mapeos planos (1 a 1). Los mapeos complejos con lógica condicional o proyecciones de EF Core se hacen a mano en services/repositories.
6. **Defensa en profundidad**: validación de negocio en backend (BusinessRuleException → 400). Frontend solo UX.
7. **Encapsulamiento entre módulos**: los services inyectan otros services (nunca repositorios de otros módulos).
8. **Documentación**: siempre en formato Markdown (.md).
9. **Tipado explícito**: evitar el uso de `var` en C#. El tipo se declara siempre.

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

---

## 🧭 Ruta de trabajo inmediata (actualizada 24/11/2026)

1. ~~**Caché de la búsqueda inteligente**~~ **Descartado** (ver sección "Decisiones Arquitectónicas Tomadas").
2. ~~**UI de Jerarquía de Categorías (`Categories.razor` + `CategoryForm.razor`)**~~ **Completado** (árbol desplegable de hasta 3 niveles en `Categories.razor`, alta con `parentId` y ruta informativa de solo lectura `parentPath` por QueryString en `CategoryForm.razor`, borrado en cascada controlado en backend).
3. **`ProductForm` con selector en cascada para asignar productos a cualquier nivel** ⬅️ **SIGUIENTE**
4. **Seed de relaciones N:M**: árbol de categorías de 3 niveles + tallas/stock/precios por variante + features coherentes + canales. *Bloqueado hasta completar el paso 3 (sembrar sobre un árbol a medias obliga a re-sembrar).*
5. **Asincronía** (Fase 2.2: RabbitMQ + Workers + Excel).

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

---

## 🟢 Bloque 1: Cierre del PIM

### ✅ Completado (Backend)

- [x] Maestros base: `DataSource` y `Marketplace` con CRUD, validaciones y seeds.
- [x] Categorías: `Category`, `CategoryFeature` (N:M con `IsRequired`), seed e integración.
- [x] **Jerarquía de Categorías (Modelo)**: `ParentId` con `OnDelete(Restrict)`.
- [x] **Guardas de jerarquía en backend**: profundidad máxima de 3 niveles en alta + `ParentId` inmutable en edición (los bucles quedan imposibles por diseño).
- [x] **Borrado en cascada controlado** de categorías, con mensajes claros (no error crudo de PostgreSQL).
- [x] Tallas: `SizeGroup`, `Size`, `ProductSize` con payload, integración en `ProductService`.
- [x] Relaciones N:M en Product: patrón quirúrgico (`Clear()` + `Add()`) en las 5 relaciones.
- [x] Atributos Flexibles (Features): modelo EAV relacional + `FeatureOptionId`.
- [x] SeedController: seed idempotente de SizeGroups, Sizes, Features, FeatureOptions, CategoryFeatures.
- [x] **Endpoint `GetMandatoryFeatures`**: `GET /api/category/GetMandatoryFeatures/{id}` (devuelve la unión con ancestros).
- [x] **Validación de obligatorias en backend con herencia acumulativa**: `ValidateProductAsync` en `ProductService` (Create/Update) sube por `ParentId`, deduplica por `FeatureId` y exige la unión. Implementado con `GetCategoryHierarchyAsync` (Include anidado, una sola consulta) + `DistinctBy` en `GetMandatoryFeatures`.
- [x] **`BusinessRuleException`**: nueva excepción en `Shared.Common` (hereda de `DomainException`), traducida a 400 por el `ExceptionMiddleware`.
- [x] **Entidad `ProductImage`**: creada en dominio con campos `StorageKey`, `Url`, `AltText`, `Order`, `IsPrimary`, `Source`, `ExternalId`, `CreatedAt`.
- [x] **Migración `AddImages`**: aplicada correctamente (tabla `ProductImages` con FK en cascada e índice compuesto `ProductId + Order`).
- [x] **Integración en `ProductService`**: patrón `Clear() + Add()` aplicado a `ProductImages` en `CreateAsync` y `UpdateAsync`.
- [x] **Enriquecimiento de descripción con IA (Qwen)**: prompt con ruta jerárquica de categoría, diccionario de features, colores y precio "desde" (mínimo de variantes).
- [x] **Regeneración condicional de embeddings** en `UpdateAsync` (solo si cambia la descripción o el vector es null).

### ✅ Completado (Frontend Blazor)

- [x] Menú lateral jerárquico (Opción B).
- [x] Maestros de catálogo: SizeGroup, Size, Category, Feature, DataSource, Marketplace.
- [x] **`Categories.razor`**: tabla desplegable con árbol de hasta 3 niveles, ViewModel `CategoryNode`, sangrado CSS, expandir/colapsar y acciones (editar, eliminar, añadir hija).
- [x] **`CategoryForm.razor`**: alta con `parentId` por QueryString y ruta del padre (`parentPath`) informativa de solo lectura. Jerarquía inmutable en edición.
- [x] `ProductForm.razor`: DTOs aplanados, Colores, Variantes, Canales (propiedad puente).
- [x] Pestaña de Características: renderizado dinámico por `DataType`.
- [x] Select de Categoría única con propiedad puente (`SelectedCategoryId`).
- [x] **Lógica de cambio de categoría**: `ConfirmModal` + `@onchange` + `_pendingCategoryId` + auto-carga de obligatorias desde el endpoint.
- [x] **Persistencia correcta de features tipo Lista**: `FeatureOptionId` viaja y se guarda.
- [x] **Helper `BuildCategoryPath`**: construye rutas jerárquicas (`Ropa > Deportiva > Mallas`) para el enriquecimiento de IA.
- [x] **Búsqueda híbrida semántica funcional**: filtros duros acoplados a `ProductSizes`, resolución de tallas por nombre, umbral de similitud configurable.

### ❌ Descartado por alcance (NO se hace)

- [ ] ~~Validación de características obligatorias en front (`FormValidation`)~~.
  Motivo: es un demostrador; la validación vive en backend. Documentado en README.
- [ ] ~~Caché de búsqueda inteligente~~.
  Motivo: texto libre único por usuario (acierto ~0); reutilizar por similitud obligaría a pagar el embedding que se quería evitar y rompería filtros duros distintos.
- [ ] ~~Guarda anti-bucle explícita en `UpdateCategoryAsync`~~.
  Motivo: innecesaria mientras `ParentId` sea inmutable en edición. Reactivar si algún día se permite reparentar.

### ⏳ UI de Jerarquía de Categorías — pieza restante

*El maestro (`Categories.razor` + `CategoryForm.razor`) y las guardas de backend están cerrados. Solo queda el lado producto.*

- [ ] **`ProductForm`**: selector en cascada para asignar productos a **cualquier nivel** de la jerarquía (no solo hojas). Debe poder parar en cualquier nivel, no forzar el descenso hasta la hoja.
- [ ] Al cambiar la categoría, la auto-carga de obligatorias debe seguir funcionando con la herencia acumulativa (el endpoint ya devuelve la unión con ancestros).

### ⏳ Seed de relaciones N:M (bloqueado por el paso anterior)

*Reglas ya acordadas en sesión, pendientes de implementar:*

- [ ] **Árbol de categorías de 3 niveles**: raíces existentes (Ropa, Calzado, Deportes, Electrónica, Hogar) + familias + hojas coherentes con las plantillas de producto.
- [ ] **Idempotencia**: producto que ya tiene tallas asignadas → skip completo (protege los productos editados a mano).
- [ ] **Detección de plantilla** por `Name`; si no casa con ninguna → skip + contador, sin inventar.
- [ ] **Tallas**: subconjunto contiguo realista del grupo correcto (EU para calzado, INT para ropa). Accesorios sin talla (Mochila, Gorra, Reloj) → `SizeGroup` nuevo **"Única"**.
- [ ] **SKU de variante**: `{SkuPadre}-{NombreTalla}` (corrige el desalineamiento detectado en los datos actuales).
- [ ] **Precio**: ~50% de productos con precio plano en todas las tallas, ~50% con variación ±10% sobre el precio base.
- [ ] **Stock de variante**: 0-50, con ~15% de tallas a 0 para poder probar `MinStock`.
- [ ] **Features coherentes**: List → `FeatureOptionId` aleatorio pero con sentido (Zapatillas→Cuero/Poliéster, Abrigos→Lana, Calcetines→Algodón). Cubrir todas las obligatorias de la rama o el update será rechazado con 400.
- [ ] **Canales**: exactamente **1 DataSource** (regla de origen único) + 0-2 Marketplaces. `ExternalCode = SKU`, `LastSyncedAt = null` (aún no sincronizado).
- [ ] ⚠️ **Mapeo completo obligatorio**: `UpdateAsync` hace `Clear() + Add()` de todas las colecciones. El seed debe reconstruir el `ProductDto` con colores, imágenes, canales y features existentes o los borrará sin querer.
- [ ] **Contadores nuevos** en `SeedResultDto`: `ProductSizesCreated`, `ProductCategoriesAssigned`, `ProductFeaturesAssigned`, `ProductsEnriched`, `ProductsSkipped`.

### ⏳ Imágenes: Backend (DTOs y mapeo)

- [ ] **`ProductImageDto`** en `BackendMaster2.Modules/Dtos/` (misma estructura que la entidad).
- [ ] **`ProductImageDto`** en `BackendMaster2.Web/Models/Dtos/` (para el cliente Blazor).
- [ ] **Propiedad `ProductImages`** en `ProductDto` y `ProductDetailDto` (backend y frontend).
- [ ] **Mapeo AutoMapper plano** en `CatalogProfile`: `CreateMap<ProductImage, ProductImageDto>()` y reverso con `.ForMember(dest => dest.Product, opt => opt.Ignore())`.
- [ ] **Mapeo manual en `ProductService`** para `Product → ProductDto` (filosofía híbrida: las colecciones anidadas se mapean a mano).

### ⏳ Refactor de Dominio: Precio y Stock a nivel de Variante (SKU)

*Objetivo: eliminar la duplicidad de datos y alinear el modelo con un PIM real.*

- [ ] **Base de datos**: migración para eliminar los campos residuales `Price` y `Stock` de la tabla `Products`.
- [ ] **Backend (Lectura)**: calcular el `Stock` total (suma de `ProductSizes`) y el `Price` (mínimo de variante) al mapear a `ProductDto`.
- [ ] **Backend (Escritura)**: `CreateAsync` y `UpdateAsync` no deben recibir ni guardar `Price`/`Stock` en la entidad `Product`.
- [ ] **Frontend (UI)**: eliminar los inputs de "Precio" y "Stock" de la pestaña "Datos Generales" del `ProductForm`.
- [ ] **Frontend (Visualización)**: mostrar Stock total y Precio ("Desde X €") como solo lectura en la ficha.
- [ ] **Revisar la búsqueda híbrida**: al desaparecer los campos residuales, el grid y los filtros deben apoyarse solo en `ProductSizes`.

### ⏳ Imágenes: Frontend (aplazado al bloque de desarrollo asíncrono)

- [ ] Pestaña de Imágenes en `ProductForm.razor`: listado ordenado, marcado de principal, subida/URL.
- [ ] Integración futura con MinIO/S3 (cuando se levante el contenedor).

### ⏳ Otros pendientes de Front

- [ ] `Products.razor`: grid de productos con filtros y ordenación (pulir).

---

## 🟡 Bloque 2: Infraestructura Asíncrona y Rendimiento

### ✅ Completado

- [x] Endpoint IA para mejorar descripción + Modal + Toast.
- [x] SignalR para notificaciones de tareas asíncronas.

### Fase 2.1: Caché Distribuida (Redis) ⬅️ **EN PROGRESO (validación final)**

*Objetivo: aliviar la carga de BBDD en el `ProductForm` (hoy hace 6-7 llamadas de maestros al abrir).*

- [x] **Levantar contenedor Redis** en `docker-compose`.
- [x] **Alcance de caché**: maestros del catálogo + DataSources/Marketplaces + lista base de productos (`maestros:products:actives|all`).
- [x] **Invalidación específica**: al crear/editar/borrar un maestro, borrar solo sus claves (`actives` y `all`).
- [x] **Refactor**: lógica de caché centralizada en `ICacheService`/`CacheService` (Modules), consumida por inyección.
- [x] **Validación final en runtime** del refactor `ICacheService` (comprobar claves en Redis Insight). *Único item que impide cerrar la fase.*
- [x] ~~**Caché de Búsquedas Híbridas (IA + pgvector)**~~ **Descartado** (ver Decisiones Arquitectónicas).
- [ ] **Utilidades adicionales de Redis** (a valorar según tiempo):
  - [ ] **Rate Limiting** en la API (contador por usuario/token con `INCR` + `EXPIRE`).
  - [ ] **Distributed Locks** para el Worker de RabbitMQ (evitar procesamiento duplicado de mensajes).
  - [ ] **Backend de Hangfire** (más rápido que PostgreSQL para estado de jobs).

### Fase 2.2: Procesamiento Asíncrono Básico (RabbitMQ + Workers)

*Caso de uso real: importación masiva de Excel. Sin dependencias externas.*

- [ ] **Levantar contenedor RabbitMQ** en `docker-compose`.
- [ ] **Contrato del mensaje**: decidir si viaja el Excel en bruto (base64) o ya parseado a DTOs (impacta tamaño de mensaje y acoplamiento).
- [ ] **Endpoint de importación** (API delgada): recibe Excel, lo encola, devuelve `202 Accepted`.
- [ ] **Background Worker**: proyecto independiente o integrado, que lea de `excel_import_queue`, procese fila a fila, guarde productos y notifique por SignalR.
- [ ] **Patrón Strategy (Preparación)**: interfaces `IMarketplaceSyncService` e `IDataSourceSyncService` para fases posteriores sin tocar el core.
- [ ] **Distributed Locks con Redis** (opcional): proteger el worker contra reprocesamiento de mensajes.

### Fase 2.3: Monitorización de Jobs (Hangfire)

- [ ] **Integración de Hangfire**: NuGet + dashboard en `/hangfire`.
- [ ] **Backend Redis para Hangfire** (si se implementa en Fase 2.1).
- [ ] **Migración de Workers a Hangfire**: sustituir/complementar BackgroundServices.
- [ ] **Monitorización de sincronizaciones**: estado de jobs de sync + reintentos.

### Fase 2.4: Integración Real con Shopify (DataSource)

- [ ] `ShopifySyncService` contra Development Store gratuita.
- [ ] Mapeo Shopify → PIM (`ProductDto` + `ProductImage` con `Source = "Shopify"`).
- [ ] Encolado en RabbitMQ/Hangfire (no bloquea UI).
- [ ] Actualización de `LastSyncedAt` en `ProductDataSource`.

### Fase 2.5: Integración Real con WooCommerce (Marketplace)

- [ ] Docker Compose para WooCommerce (WordPress + Woo + MySQL).
- [ ] `WooCommerceSyncService` contra API REST (`POST /wp-json/wc/v3/products`).
- [ ] Mapeo PIM → WooCommerce (incluyendo imágenes).
- [ ] Gestión de errores y reintentos desde Hangfire.
- [ ] Actualización de `LastSyncedAt` en `ProductMarketplace`.

### Fase 2.6: Storage de Imágenes (MinIO/S3)

*Nota: la entidad y migración ya están en Bloque 1. Aquí se implementa el backend de subida.*

- [ ] **Levantar contenedor MinIO** en `docker-compose` (compatible S3).
- [ ] **Servicio `IStorageService`** en Modules: interfaz abstracta contra S3 (SDK `AWSSDK.S3`), apuntando a MinIO local.
- [ ] **Endpoint de subida** en API: recibe archivo, lo sube a MinIO, devuelve `StorageKey` + `PublicUrl`.
- [ ] **Worker de procesamiento de imágenes** (opcional): descarga URL externa, redimensiona con `ImageSharp`, sube a MinIO.
- [ ] **Frontend**: pestaña de imágenes en `ProductForm` con carrusel, marcado de principal, subida.

### Fase 2.7: Otras integraciones asíncronas (Opcional)

- [ ] Importaciones masivas con progreso en tiempo real vía SignalR.
- [ ] Elasticsearch + Kibana para búsqueda y logs.

---

## 🟠 Bloque 3: Calidad y Testing (Ligero)

*Objetivo: asegurar lo justo y necesario para dar confianza al Bloque 4.*

- [ ] Tests unitarios (xUnit) para la validación de obligatorias en `ProductService`, **incluida la herencia acumulativa** (padre con obligatoria, hoja sin ella).
- [ ] Tests de integración con Testcontainers (PostgreSQL) para seed jerárquico y migraciones.
- [ ] (Opcional) Tests de arquitectura básicos con ArchUnitNET (ej: "Los Controllers no pueden inyectar DbContext directamente").

---

## 🔵 Bloque 4: Despliegue y Producción

- [ ] **Docker Compose completo**: API + PostgreSQL + RabbitMQ + Redis + MinIO + Hangfire (+ WooCommerce opcional).
- [ ] **CI/CD**: pipeline básico con GitHub Actions (Build + Test + Push imagen Docker).
- [x] **README de alcance**: `README.md` creado (versión reducida para entrevistadores) con objetivo, limitaciones explícitas, estado actual, stack, estructura de proyectos y decisiones de arquitectura.
- [ ] **Monitoreo básico**: logs centralizados con Serilog.

---

## 🟣 Bloque 5: IA y Búsqueda Avanzada

### ✅ Completado

- [x] Búsqueda híbrida semántica (`pgvector` + filtros duros) con umbral configurable.
- [x] Extracción de intención de búsqueda con IA.
- [x] Seed de 200+ productos mock con descripciones ricas.
- [x] Enriquecimiento de descripción con contexto (Categoría, Features, Colores, Precio "desde").
- [x] **Extracción de intención simplificada**: `GenerateProductSearchIntent` extrae `ProductQuery` (semántica), `ColorQuery`, `MinPrice`, `MaxPrice`, `SizeNames` (lista) y `MinStock`. Categoría y features se confían al embedding de la descripción enriquecida.
- [x] **Filtros duros acoplados**: precio, stock y tallas se aplican dentro de `.Any()` sobre `ProductSizes`.

### ⏳ Pendiente (futuro)

- [ ] Agente conversacional sobre la API (Semantic Kernel / MCP).
- [ ] Asistente integrado en el front Blazor.
- [ ] Aplicación de RAG sobre el catálogo.

---

## 🚀 Exploración Power Platform (Complementario / Post-Bloque 2)

*Nota: NO integrar en los bloques principales para evitar desvío de foco.*

- [ ] **Power App de consulta**: Canvas App consumiendo la API para listar y filtrar productos.
- [ ] **Power Automate**: flujo que escuche Webhook "ProductoCreado" → email/SharePoint.
- [ ] **Power BI**: conexión a PostgreSQL → dashboard de métricas (stock por categoría, productos pendientes de sync).
- [ ] **Copilot Studio**: agente conversacional sobre Power Platform.
- [ ] Documentar en README como "Extensibilidad Enterprise".

---

## 🎨 Mejoras de UX aplazadas (Backlog de UI)

*Se posponen indefinidamente a menos que sobre tiempo tras completar los Bloques 1 y 2.*

- [ ] Chip/Tag Input para creación en lote de tallas desde `SizeGroup`.
- [ ] Refactor jerarquía `PageBaseComponent` / `FormBaseComponent`.
- [ ] Unificar estilo de rutas de endpoints (REST sustantivos vs verbos RPC).

---

## 📝 Notas para el README (Limitaciones y alcance del demostrador)

> **Esta sección alimenta el capítulo "Alcance y Limitaciones" del README.**
> Su objetivo es dejar claro al lector (y al entrevistador) qué decisiones se tomaron a propósito y qué queda fuera por alcance, demostrando conocimiento del dominio real de un PIM.

### 🎯 Qué ES este proyecto

- Un **demostrador técnico** de arquitectura .NET + Blazor + PostgreSQL + IA.
- Muestra un modelo de dominio PIM simplificado pero funcional (Categorías jerárquicas, Features EAV, Tallas con payload, Imágenes, Canales).
- Implementa búsqueda híbrida semántica con `pgvector` + extracción de intención por IA.
- Incluye infraestructura asíncrona (RabbitMQ, Redis, SignalR) preparada para casos de uso reales (importación Excel, sincronización con Marketplaces).

### ❌ Qué NO es (limitaciones explícitas)

1. **No es un PIM operativo**: le faltan capacidades críticas para producción.
2. **Sin validaciones de frontend**: la validación de negocio vive exclusivamente en backend (defensa en profundidad). El frontend no bloquea el guardado.
3. **Sin multidioma (i18n)**: ni en la UI ni en los datos de producto.
4. **Sin multimoneda**: los precios son un único valor numérico. Un PIM real maneja divisas, tipos de cambio y listas de precios por mercado.
5. **Modelo de dominio en evolución (Stock/Precio)**: modelados a nivel de talla (`ProductSizes`), pero **no a nivel de color** (`ProductOptions` es una tabla de unión simple sin payload). La tabla `Product` conserva campos `Price` y `Stock` **residuales** pendientes de eliminación. En un PIM real, precio y stock viven en la **Variante (SKU)**: combinación única de `Producto + Talla + Color`.
6. **Sin gestión real de imágenes/assets**: la entidad `ProductImage` y su migración existen, pero no hay MinIO/S3, ni endpoint de subida, ni UI de gestión. Solo URLs externas.
7. **Sin versionado / audit trail**: no hay historial de cambios ni quién modificó qué.
8. **Sin workflows de aprobación**: no existe "Borrador → Revisión → Aprobado → Publicado".
9. **Sin concurrencia optimista**: no hay `rowversion` ni control de ediciones simultáneas.
10. **Sin RBAC fino**: solo autenticación JWT básica. No hay permisos por rol/usuario.
11. **Sin paginación real de servidor**: las listas se traen completas (funcional para la demo, inviable en producción).
12. **Sin integración real con Marketplaces**: las entidades existen, pero Shopify/WooCommerce están pendientes.
13. **Sin importación masiva**: el endpoint de Excel y el Worker de RabbitMQ están pendientes (Fase 2.2).
14. **Sin gestión de marcas**.

### 🔮 Evolución futura (si se continuara el proyecto)

- Migración a DDD canónico de 4 capas (Domain / Application / Infrastructure / Presentation).
- Evolución del modelo a **Variantes (SKU)** con Stock y Price a nivel de variante.
- **Partir Auth**: identidad en Modules, emisión de tokens en Api.
- Implementación de `IStorageService` contra MinIO/S3 para gestión real de imágenes.
- Agente conversacional sobre la API (Semantic Kernel / MCP).
- Servicio Centralizado de Notificaciones (SignalR + Redis/RabbitMQ) para desacoplar Hubs de APIs de negocio.

---

## 🏛️ Arquitectura y Evolución (Futuro)

### ⏳ Partir Auth por responsabilidad
*Detectado 24/11/2026. No bloquea el Bloque 1: Auth funciona.*

`Api/Infrastructure/Services/AuthService` concentra dos responsabilidades distintas: **identidad** (negocio: BCrypt, usuario activo) y **tokens** (infraestructura HTTP: firma JWT, ciclo de vida del refresh). La costura natural está entre `ValidateCredentialsAsync` y `CreateAccessToken`.

Fugas concretas:
- Api inyecta `IUserRepository` (persistencia de Modules) en lugar de un servicio.
- Api devuelve entidades `User` en vez de DTOs.
- `Modules/Auth` carece de capa `Services`: es un módulo sin capa de aplicación.

Objetivo propuesto:
- [ ] `Modules/Auth/Services/UserService` → credenciales, usuarios y ciclo de vida del refresh token. Expone DTOs, no entidades.
- [ ] `Api/Infrastructure/Services/TokenService` + `JwtSettings` → solo firmar/validar JWT.
- [ ] `AuthController` orquesta: identidad (Modules) + token (Api).
- [ ] Decidir dónde vive `RefreshTokenDays`: es política de sesión, no config de firma JWT.

Coste: medio (namespaces, DI en `Program.cs`, controller).
**Nota**: no mover `AuthService` a Modules sin mover también `JwtSettings`; Modules no puede referenciar Api.

### Otros

- [ ] Migración a DDD canónico de 4 capas: separar Domain de Data, crear capa Application independiente.
- [ ] Evaluar migración a Servicio Centralizado de Notificaciones (SignalR + Redis/RabbitMQ) para desacoplar Hubs de APIs de negocio.
- [ ] UCP (Universal Commerce Protocol) como micro-proyecto de comercio agéntico.
- [x] **Filosofía de mapeo consolidada**: AutoMapper solo para planos (1 a 1); complejos a mano. *(Ya es principio permanente #5.)*
- [ ] **Evolución del modelo a Variantes (SKU)**: mover `Stock` y `Price` de `Product` a una entidad `ProductVariant` (Producto + Talla + Color). El stock del producto padre se calcularía como suma de stocks de variantes. *(Aportación de Germán)*.