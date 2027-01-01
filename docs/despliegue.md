# Guía de despliegue

Cómo están montados los ambientes de BrainArena y cómo publicar un cambio. Las variables de la API se
explican en [produccion.md](produccion.md). Este repositorio es público: aquí no se escriben contraseñas,
claves ni cadenas de conexión.

## Regla principal

**Todo cambio pasa primero por `staging`, se prueba y solo después se publica en `main`.**

```text
rama de trabajo → PR a staging → probar en el ambiente de pruebas → PR de staging a main → publicar en Render
```

El control `Verify promotion source` falla si un PR a `main` no viene de `staging`. Los controles aún no
son obligatorios en GitHub, así que revisa que estén en verde antes de mezclar.

## Ambientes

| | Pruebas | Real |
| --- | --- | --- |
| Rama | `staging` | `main` |
| Web | Vercel, proyecto `brain-arena`: https://brain-arena-sepia.vercel.app | Render, `brainarena-web-production`: https://brainarena.net |
| API | Render gratis, `brainarena-api`: https://brainarena-api-eu56.onrender.com | Render de pago, `brainarena-api-production`: https://api.brainarena.net |
| Base de datos | Neon | Render, `brainarena-db-production` (PostgreSQL 16) |
| Publicación | Automática al mezclar en `staging` | Manual |
| Pagos | Simulados | Desactivados |

Los dos ambientes no comparten base, cuentas ni secretos. No copies datos ni credenciales de uno al otro.

La consola de Vercel llama "Production" a su despliegue de `staging`. Para nosotros es el ambiente de pruebas.

## Publicar un cambio

### 1. Llevarlo a pruebas

1. Crea la rama desde `staging` y abre el PR hacia `staging`.
2. Espera los controles: `Backend tests`, `Frontend tests`, `API image` y `Verify promotion source`.
3. Mezcla. Vercel y Render publican la versión nueva.
4. Comprueba que `/health/ready` de la API de pruebas responda `{"status":"ok"}`. El servidor gratuito se
   duerme y puede tardar cerca de un minuto en despertar.
5. Prueba el cambio en la web de pruebas. Si toca partidas, juega una completa con dos cuentas.

### 2. Pasarlo a `main`

1. Abre un PR de `staging` a `main` y espera los mismos controles.
2. Mezcla con **merge commit**. No uses squash: separaría el historial de las dos ramas.

Mezclar en `main` **no publica nada** todavía.

### 3. Publicarlo en el ambiente real

Hazlo cuando no haya partidas en curso. Las partidas viven en la memoria del servidor y un reinicio las corta.

1. Mira en https://brainarena.net/lobby que no haya partidas en vivo. Las prácticas en solitario y las salas
   privadas también se cortan, así que elige una hora tranquila.
2. Si el cambio trae migraciones, confirma antes que la base tenga un punto de recuperación reciente
   (Render → `brainarena-db-production` → **Recovery**).
3. En Render, abre `brainarena-api-production` → **Manual Deploy** → **Deploy latest commit**.
4. Espera `Your service is live` y revisa que el commit sea el último de `main`. Las migraciones se aplican
   solas al arrancar.
5. Haz lo mismo en `brainarena-web-production`.

Publica primero la API y después la web, para que la web nueva no llame a rutas que aún no existen. Una API
nueva debe seguir funcionando con la web anterior durante esos minutos.

### 4. Comprobarlo

- https://api.brainarena.net/health/ready responde `{"status":"ok"}`.
- https://brainarena.net/lobby abre sin el aviso "Se perdió la conexión con el servidor".
- Una práctica de 5 preguntas llega hasta los resultados.
- https://www.brainarena.net lleva a https://brainarena.net.

## Volver a la versión anterior

1. En Render, abre el servicio y busca en **Events** o **Deploys** el último despliegue que funcionaba.
2. Elige **Rollback**. Hazlo en la API y en la web si cambiaron las dos.
3. Corrige el problema con el recorrido normal, empezando por `staging`.

Volver atrás **no deshace las migraciones**. Por eso conviene que una migración solo agregue cosas y que las
eliminaciones vayan en una publicación posterior. Si los datos quedaron dañados, usa **Recovery** en la base:
crea otra base con el estado de un momento anterior (hasta 3 días en el plan actual), y después hay que
cambiar `ConnectionStrings__Default` en la API. Esta restauración todavía no se ha practicado.

## Configuración actual en Render

Los tres recursos se crearon a mano el 24 de diciembre de 2026, en la región Ohio.

### API: `brainarena-api-production`

- Docker, rama `main`, carpeta raíz `backend`, publicación automática apagada.
- Plan de 0,5 CPU y 512 MB, **una sola instancia**. No la aumentes mientras las partidas vivan en memoria.
- Ruta de salud: `/health/live`. Render detecta solo el puerto 8080 de la imagen.

| Variable | Valor |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT` | `Production` |
| `AllowedHosts` | `api.brainarena.net;brainarena-api-production.onrender.com` |
| `Cors__AllowedOrigin` | `https://brainarena.net` |
| `ForwardedHeaders__Enabled` | `false` |
| `Store__PaymentProvider` | `Disabled` |
| `Sms__Provider` | `None` |
| `ConnectionStrings__Default` | Secreto: "Internal Database URL" de la base |
| `Jwt__SigningKey` | Secreto generado en Render, distinto al de pruebas |

### Web: `brainarena-web-production`

- Sitio estático, rama `main`, carpeta raíz `frontend`, publicación automática apagada.
- Construcción: `npm ci && npm run build`. Carpeta publicada: `dist/frontend/browser`. `NODE_VERSION=24`.
- Regla **Rewrite** de `/*` a `/index.html`, para que funcionen los enlaces directos.
- Render ya envía `max-age=0`, así que el navegador siempre comprueba si hay una versión nueva.

En `brainarena-web-production.onrender.com` la web abre, pero **no se conecta con la API**. Es lo esperado:
solo `https://brainarena.net` está en `frontend/src/app/core/backend.ts` y en `Cors__AllowedOrigin`. Si algún
día cambia el dominio, hay que cambiar los dos.

### Base de datos: `brainarena-db-production`

- 1 GB de disco, **sin crecimiento automático**. Si se llena, Render puede suspenderla, así que hay que
  revisar el espacio y ampliarlo a mano.
- Cerrada a internet: no tiene direcciones externas permitidas. Solo entra la API por la red privada.

## Dominio

`brainarena.net` se compró en Vercel y sus registros se administran allí (**Domains** → `brainarena.net` →
**DNS Records**).

| Nombre | Tipo | Valor |
| --- | --- | --- |
| *(vacío)* | A | `216.24.57.1` |
| `www` | CNAME | `brainarena-web-production.onrender.com` |
| `api` | CNAME | `brainarena-api-production.onrender.com` |

Los registros con candado son de Vercel. Los tres `CAA` autorizan a quienes emiten los certificados. Render
emite y renueva los certificados. El dominio no debe conectarse al proyecto de Vercel, que es el de pruebas.

## Costo mensual

Precios de diciembre de 2026, en dólares y sin impuestos.

| Recurso | Costo |
| --- | --- |
| API | 7,00 |
| Base de datos | 6,00 |
| Disco de 1 GB | 0,30 |
| Web, certificados y dominios conectados | 0,00 |
| **Total** | **13,30** |

Aparte, la renovación del dominio cuesta 13,50 al año. El plan incluye 2 dominios y ya se usan los dos
(`www` no cuenta). Cada dominio adicional cuesta 0,25 al mes.

## Pendientes

- [ ] Crear la primera cuenta de administrador: poner `Admin__Email` y `Admin__Password` en la API, publicar,
      entrar y retirar las dos variables.
- [ ] Jugar una partida entre dos personas en brainarena.net.
- [ ] Practicar la restauración de la base.
- [ ] Configurar avisos de caída del servidor y de espacio en disco.
- [ ] Hacer obligatorios los controles de GitHub en `staging` y `main`.
- [ ] Corregir: un espectador sin cuenta llega a la página de inicio de sesión al terminar la partida, en vez
      de ver los resultados.
- [ ] Confirmar precios y conectar Mercado Pago antes de activar las compras.
