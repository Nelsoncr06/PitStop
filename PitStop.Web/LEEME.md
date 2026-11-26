# PitStop.Web

Aplicación ASP.NET Core MVC con vistas Razor para los cuatro roles del taller. Recepción registra el ingreso, el mecánico documenta el trabajo, recepción factura, cobra y entrega, y el cliente consulta sus servicios y descarga la factura. Administración mantiene los usuarios y catálogos y comparte la consulta de reportes con recepción.

El proyecto incluye las ocho etapas del frontend. La evidencia de escritorio y móvil, las correcciones y las comprobaciones pendientes en Azure están en [VERIFICACION.md](VERIFICACION.md).

## Agregar a la solución

1. Si la solución ya contiene `PitStop.Web`, integra la carpeta de esta versión en ese proyecto y conserva las configuraciones propias de tu entorno. En una solución nueva, extrae la carpeta junto a `PitStop.API`.
2. Abre la solución en Visual Studio con el SDK de .NET 10. Si el proyecto aún no forma parte de la solución, agrega `PitStop.Web/PitStop.Web.csproj` como proyecto existente. Selecciona `PitStop.Web` como proyecto de inicio.
3. Ejecuta el perfil `PitStop.Web` y entra a <https://localhost:7264>. Inicia sesión con tu cuenta del entorno de pruebas de PitStop.

Puedes compilar y ejecutar la web desde la carpeta de la solución.

```powershell
dotnet build .\PitStop.Web\PitStop.Web.csproj
dotnet run --project .\PitStop.Web\PitStop.Web.csproj --launch-profile PitStop.Web
```

Si Windows todavía no confía en el certificado de desarrollo, ejecuta `dotnet dev-certs https --trust` antes de abrir la web.

## Configuración y estructura

- `appsettings.json` apunta a la API de pruebas publicada en Azure. Puedes elegir otra instancia con la variable de entorno `PitStopApi__BaseUrl`.
- `Controllers` recibe las solicitudes web y verifica los permisos asociados al rol. `Views` presenta los formularios y los datos. `Models` contiene los contratos HTTP y los modelos de pantalla.
- `Services/PitStopApi.cs` centraliza las solicitudes HTTP, la lectura de respuestas y los errores. Los importes y las reglas del taller vienen de la API.
- `Services/SesionesWeb.cs` administra los JWT en memoria del servidor. La cookie web es `HttpOnly` y se transmite de forma segura bajo HTTPS. Reiniciar el proceso web requiere iniciar sesión de nuevo.
- Los formularios POST usan protección antifalsificación. La API valida la titularidad y asignación de cada recurso.

## Verificación desde el navegador

1. Entra como **Recepcionista** y abre **Órdenes de trabajo**. Busca por placa y estado, comprueba el número de la orden y abre su detalle. El enlace superior devuelve a la lista con los filtros y la página usados.
2. Entra como **Mecánico**. Comprueba que **Mis órdenes** muestre las asignadas a esa cuenta.
3. Entra como **Cliente**. Abre su portal y verifica que la lista del taller requiere un rol autorizado.
4. Cierra sesión y vuelve a abrir una ruta protegida. El sistema debe pedir acceso de nuevo.

### Probar una orden desde el ingreso hasta la facturación

1. Como **Recepcionista**, abre **Nueva orden**. Busca por nombre, identificación o placa. Selecciona al cliente y un vehículo activo. El kilometraje registrado aparece como el mínimo permitido.
2. Escribe el motivo y crea la orden. Puedes asignar al mecánico al crearla o usar **Asignar mecánico** en el detalle de la orden **Recibida**.
3. Como **Mecánico**, abre **Mis órdenes**, inicia el diagnóstico y guarda las observaciones. Puedes marcar varios códigos OBD-II. Los que ya están asociados se muestran en su propia sección.
4. Inicia la reparación, agrega por lo menos una línea de servicio o repuesto y comprueba el subtotal. Selecciona **Marcar lista para entrega**. Recepción ya puede encontrarla con ese estado y usar **Generar factura**.

### Probar el cobro y la entrega en Azure

1. Como **Recepcionista** o **Administrador**, abre la factura y selecciona **Registrar pago**. Comprueba el total y el destinatario. Para tarjeta o transferencia, escribe la referencia antes de confirmar.
2. En **Seguimiento**, comprueba que la factura esté **Pagada** y usa **Actualizar estado** para consultar el último envío. Compara el PDF que recibió el cliente con el que descarga la web. Si el envío figura como **Fallido**, puedes usar **Reenviar factura** sobre el mismo comprobante.
3. Desde la factura pagada, selecciona **Entregar vehículo** y confirma. Al abrir la factura de nuevo, la orden debe figurar como **Entregada**.

### Probar el portal después de una transferencia

1. Abre **Mis vehículos** como cliente titular. En otra sesión, cambia el estado de la orden desde el taller y comprueba que el portal abierto lo muestre tras la siguiente consulta.
2. Usa un vehículo de prueba con una orden entregada y su factura. Transfiérelo en Recepción a la ficha de otra cuenta de Cliente.
3. Como titular anterior, entra a **Historial de servicios** y elige la placa. Abre el trabajo entregado y descarga el PDF de la factura desde **Mis facturas**. Puedes consultar el historial aunque ya no tengas vehículos vinculados.
4. Como nuevo titular, confirma que el vehículo y sus alertas vigentes aparecen en **Mis vehículos**. El historial y las facturas muestran los servicios asociados a tu cuenta.

### Probar administración y reportes

1. Como **Administrador**, abre **Configuración**, cambia el umbral de aviso en días, guarda y recarga la pantalla. Comprueba el nuevo valor. En las pruebas también puedes gestionar usuarios, códigos OBD-II y tipos de servicio desde sus respectivos módulos.
2. Abre **Reportes** como **Administrador** o **Recepcionista**. Elige las dos fechas de Costa Rica. Compara las órdenes, los servicios frecuentes, los importes facturados y pagados y la lista de pendientes con las cinco respuestas de la API para ese mismo período.
3. Abre las tarjetas **Órdenes de trabajo** e **Ingresos cobrados** del panel de administración. Ambas conservan el período mostrado en el panel. Un **Mecánico** o **Cliente** que abre `/reportes` recibe HTTP 403.

## Preparar la publicación

Desde la carpeta de la solución, el siguiente comando genera la carpeta que se puede desplegar como aplicación web independiente.

```powershell
dotnet publish .\PitStop.Web\PitStop.Web.csproj -c Release -warnaserror -o .\publicado\PitStop.Web
```

El ajuste de aplicación `PitStopApi__BaseUrl` selecciona la dirección HTTPS de la API de destino. Al iniciar con el perfil local se utiliza la instancia de pruebas indicada en `appsettings.json`.
