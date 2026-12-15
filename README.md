# Clase16 - Manejo de excepciones con Middleware

API de productos (VB.NET, ASP.NET Core net10.0, EF Core + SQL Server). Controller -> Service -> Repository. El endpoint de productos mantiene filtro `precioMinimo`, orden por precio ascendente, paginación y `AsNoTracking` + `Select`, sin Try/Catch locales.

## Qué es el middleware y dónde va

Un middleware es un componente del pipeline HTTP: recibe el request, llama al siguiente (`_next`) y puede actuar antes y después. `ManejoErroresMiddleware` envuelve la llamada al siguiente en un Try/Catch.

Se registra **primero** (`app.UseMiddleware(Of ManejoErroresMiddleware)()`) porque cada request pasa por los middlewares en orden y la respuesta vuelve en orden inverso: el primero es el más externo, así que atrapa excepciones de todo lo que viene después (routing, controllers, services, EF). Si estuviera después de otro, las fallas de ese otro quedarían sin cubrir.

## Excepción -> HTTP -> log -> cliente

| Excepción | Status | Log | El cliente ve |
|---|---|---|---|
| `NotFoundException` | 404 | Warning, sin stack (mensaje, método, ruta, traceId) | El mensaje de la excepción |
| `BadRequestException` | 400 | Warning, sin stack | El mensaje de la excepción |
| `ConflictException` | 409 | Warning, sin stack | El mensaje de la excepción |
| `BadHttpRequestException` | 400 | Warning, sin stack | Mensaje genérico de formato |
| `DbUpdateConcurrencyException` | 409 | Error con excepción completa | "El registro fue modificado por otro usuario..." |
| `DbUpdateException` | 409 | Error con excepción completa (incluye InnerException) | Mensaje genérico de conflicto de datos |
| `SqlException` | 503 | Error con excepción completa | "El servicio de datos no está disponible..." |
| Cualquier otra | 500 | Error con excepción completa | Mensaje genérico |

Formato de toda respuesta de error: `{"estado":..,"mensaje":..,"traceId":..}`. El `traceId` (`HttpContext.TraceIdentifier`) también va en el log, así soporte puede cruzar el reclamo del usuario con el stack trace. Stack trace, InnerException, nombres de tablas o constraints van solo al log, nunca a la respuesta.

`DbUpdateConcurrencyException` hereda de `DbUpdateException`, por eso su `Catch` va antes: VB toma el primer `Catch` que coincide.

## Esperado de negocio vs excepción técnica

No todo error es una falla técnica. Un producto o categoría inexistente es una situación **esperada**: el sistema funciona bien, el dato no está -> 404, log Warning sin stack. Una `SqlException`, `NullReferenceException` o `DbUpdateException` es una falla **técnica**: algo se rompió y alguien tiene que investigarlo -> log Error con stack completo, y el cliente recibe un mensaje genérico.

## Manejo local vs centralizado

- **Local**: Try/Catch en cada método. Se repite el mismo código, cada desarrollador responde distinto, es fácil olvidarse de uno y se filtra información interna por descuido.
- **Centralizado**: los services lanzan excepciones con significado (`NotFoundException`, etc.) y un único middleware decide status, mensaje y log. Controllers y services quedan limpios y el formato de error es uniforme.

## Preparación (antes de correr la API)

La API **no crea la base de datos**: no usa migraciones ni `EnsureCreated()`. La base, las tablas y los datos de ejemplo salen de un script SQL que hay que ejecutar una vez.

Requisitos:
- SQL Server Express con la instancia `localhost\SQLEXPRESS` (es la que usa el connection string de `appsettings.json`).
- .NET SDK 10.

Crear la base:

```
sqlcmd -S localhost\SQLEXPRESS -E -i Scripts\ProductosLinqDB.sql
```

También se puede abrir `Scripts/ProductosLinqDB.sql` en SSMS y ejecutarlo completo.

El script crea la base `ProductosLinqDB`, las tablas `Categorias` y `Productos` (con su clave foránea), 4 categorías y 5 productos. Es idempotente: cada paso comprueba si ya existe, así que se puede ejecutar varias veces sin duplicar datos.

Si se usa otra instancia de SQL Server, ajustar `ConnectionStrings:DefaultConnection` en `appsettings.json`.

Si se corre la API sin ejecutar el script, el endpoint de productos responde **503**: es el middleware convirtiendo la `SqlException` (base inexistente) en un mensaje genérico, y el detalle queda solo en el log.

## Cómo probar

1. Levantar la API en Development (Swagger en `http://localhost:5090/swagger`).
2. Endpoint de productos:

```
GET /api/producto/categoria/{categoriaId}?precioMinimo=100&pagina=1&tamanioPagina=5
```

Categoría inexistente -> 404; `pagina=0` -> 400; `pagina=abc` -> 400 con traceId; ruta inexistente -> 404; método no permitido -> 405. Todos con el formato `{"estado","mensaje","traceId"}`.

Los controllers y services no tienen Try/Catch: todo lo resuelve el middleware. Revisá la consola para comparar los logs Warning (sin stack) con los Error (con stack), por ejemplo apagando SQL Server y consultando productos (503).
