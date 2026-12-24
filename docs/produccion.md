# Preparar la beta para producción

Para publicar un cambio o consultar los ambientes, sigue la [guía de despliegue](despliegue.md).

La [plantilla de la API](../.env.production.example) enumera las variables sin incluir credenciales.
Configúralas en el gestor de secretos del servicio que ejecuta la API. Mantén cualquier copia local
fuera del repositorio y de las carpetas sincronizadas. Angular solo necesita las rutas relativas
`/api` y `/hubs`. El archivo `docker-compose.yml` está reservado al desarrollo local.

## Configuración mínima

Usa el entorno `Production`. Si defines `DOTNET_ENVIRONMENT` y `ASPNETCORE_ENVIRONMENT`, ambos
deben coincidir. La API valida los ajustes antes de abrir PostgreSQL, aplicar migraciones o crear usuarios.

| Variable | Valor esperado |
| --- | --- |
| `AllowedHosts` | Nombres de host que recibe la API, separados por punto y coma, sin puertos ni comodines. Por ejemplo, `api.example.com;arena.example.com`. |
| `Cors__AllowedOrigin` | Origen HTTPS exacto del navegador, como `https://arena.example.com`. Omite la barra final y las rutas. También se comprueba el origen de WebSocket. |
| `ConnectionStrings__Default` | Cadena Npgsql con servidor, base, usuario, contraseña y `SSL Mode=VerifyFull`. Desactiva el registro de parámetros y los detalles de errores. |
| `Jwt__SigningKey` | Clave privada de la API. Genera al menos 32 bytes aleatorios en un gestor de secretos y guárdalos en Base64. Usa una clave distinta por entorno. Cambiarla invalida los JWT anteriores. |

Ejemplo de formato para PostgreSQL gestionado con contraseña y TLS, incluido Neon

```text
Host=<servidor>;Port=5432;Database=<base>;Username=<usuario>;Password=<secreto>;SSL Mode=VerifyFull;GSS Encryption Mode=Disable
```

Usa el nombre DNS del certificado del servidor. Si la autoridad es privada, monta su certificado de
confianza de solo lectura e indica `Root Certificate=/ruta/ca.crt`. La validación TLS sigue activa
cuando se desactiva la negociación GSS. El usuario de la API necesita permisos para las migraciones
de EF Core que se ejecutan en cada arranque normal.

## Ambientes en Render

| Ambiente | Rama | Web | API |
| --- | --- | --- | --- |
| Pruebas | `staging` | `https://brain-arena-sepia.vercel.app` | `https://brainarena-api-eu56.onrender.com` |
| Real | `main` | `https://brainarena.net` | `https://api.brainarena.net` |

- La web llama directamente a la API de su ambiente. La lista está en `frontend/src/app/core/backend.ts`.
  Cada API acepta un solo origen en `Cors__AllowedOrigin`.
- En Render, los límites por persona usan `CF-Connecting-IP`, que su red sobrescribe. La API detecta
  Render con la variable `RENDER`, que el propio servicio define. No actives `ForwardedHeaders` allí.
- La base real de Render se usa con su nombre privado (`dpg-…-a`, sin dominio), que solo existe dentro de
  su red y tiene un certificado autofirmado. Solo en ese caso la API acepta `SSL Mode=Require`. Con el
  nombre público sigue exigiendo `VerifyFull`. En `ConnectionStrings__Default` se puede pegar tal cual la
  "Internal Database URL" de Render (`postgresql://…`). Desactiva el acceso externo a esa base.
- La API abre como máximo 20 conexiones a PostgreSQL. Para otro valor, añade `Maximum Pool Size`.
- `/health/live` comprueba el proceso y sirve como ruta de salud del proveedor. `/health/ready`
  comprueba también la base. No la consultes de forma continua: mantendría Neon encendida.

## Acceso y servicios opcionales

- **Administrador inicial.** Para una base nueva, define juntos `Admin__Email` y `Admin__Password`.
  Usa una contraseña independiente de al menos 16 caracteres. Tras comprobar el acceso, retira ambas
  variables. Si ya existe el administrador, se conserva su contraseña. La inicialización se detiene
  si el correo pertenece a un jugador. Si antes configuraste únicamente `Admin__Password`, completa
  el par o retíralo cuando ya tengas acceso administrativo.
- **Todo gratis.** Mientras `FreePlay__EverythingFree` sea `true` (valor incluido en `appsettings.json`), no hay
  precios, compras ni límite de tiempo, y todos los estilos están disponibles, sin importar el proveedor de pagos.
  Para volver a cobrar, ponla en `false` y configura los pagos como se explica a continuación.
- **Pagos.** Con `Store__PaymentProvider=Disabled` se conservan catálogo, compras anteriores y tiempo
  gratuito. El intento de compra nuevo devuelve 503. Confirma los precios antes de elegir `MercadoPago`.
  Configura el token de acceso, el secreto del webhook, la URL pública HTTPS de la API y el origen
  HTTPS del frontend indicado en CORS. El webhook recibe `POST /api/store/webhooks/mercadopago`.
- **Acceso externo.** Google requiere `Auth__Google__ClientId`. Facebook requiere el ID y el secreto
  de la aplicación juntos. Deja `Sms__Provider=None` o configura los tres campos de Twilio de la
  plantilla. Los SMS y pagos simulados quedan reservados al desarrollo.

## Tráfico y persistencia

- Usa una sola instancia de la API. Durante una partida, SignalR y el estado de la sala residen en
  memoria. Un reinicio interrumpe las partidas activas. Coordina la publicación de la API y Angular
  fuera de partidas en curso y conserva una copia recuperable antes de aplicar migraciones.
- Termina HTTPS en el proveedor o proxy de entrada. El puerto 8080 de la imagen corresponde al
  tráfico interno. Si conservas Vercel y Render, comprueba que las rutas `/api/*` y `/hubs/*`
  lleguen a la API antes de aplicar la ruta de respaldo de la SPA. Verifica WebSocket con dos sesiones
  y revisa también la reconexión. La negociación HTTP por sí sola no confirma el transporte utilizado.
- Con `ForwardedHeaders__Enabled=false`, la API usa la IP de la conexión. Para distinguir clientes
  detrás de un proxy, habilita la opción solo si el proxy sobrescribe las cabeceras e identifica sus
  IP de confianza mediante `ForwardedHeaders__KnownProxies__0`, `__1`, etc. Evita el interruptor
  global `ASPNETCORE_FORWARDEDHEADERS_ENABLED`. Comprueba que los límites por IP no agrupen a todos
  los jugadores. Excluye los parámetros de consulta de los registros de acceso de cada proveedor.
- Los JWT dependen de `Jwt__SigningKey`. Las claves auxiliares de ASP.NET Data Protection se mantienen
  en memoria. El aviso `XmlKeyManager[35]` se refiere al cifrado XML de ese almacén. Si se añaden
  cookies o datos protegidos que deban sobrevivir a reinicios, configura almacenamiento persistente
  y cifrado antes de activar esas funciones.

## Comprobaciones locales sin despliegue

Desde la raíz, con Docker y los valores de prueba en un archivo privado externo, ejecuta

```bash
docker build --no-cache -t brainarena-api-check:local ./backend
docker run --rm --network none --env-file /ruta/privada/produccion.env brainarena-api-check:local --check-config
```

El segundo comando valida el formato de los ajustes y termina con código 0 si son válidos o 1 si
faltan datos. Se ejecuta sin abrir conexiones ni modificar bases. La validez de las credenciales se
comprueba por separado.
El arranque normal sí ejecuta migraciones, inicialización y cierre de partidas interrumpidas.

Audita también los proyectos de pruebas y las dependencias transitivas con el SDK 10.0.405 o posterior
de la serie 10. Usa los runtimes .NET y ASP.NET Core 10.0.16 o un parche posterior de la serie 10.

```bash
dotnet restore backend/BrainArena.slnx --force-evaluate --no-http-cache -p:Configuration=Release -p:NuGetAuditMode=all -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905
dotnet package list --project backend/BrainArena.slnx --vulnerable --include-transitive --no-restore
```

Prueba los [flujos de dos jugadores](../README.md#private-invitations-and-multiplayer-checks) con
una base desechable y contrasta los resultados con la clasificación de cada jugador. Los servicios
externos requieren pruebas independientes con credenciales de prueba del proveedor.
