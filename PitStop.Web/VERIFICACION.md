# Verificación del frontend PitStop

**Resultado local.** Se completaron 196 comprobaciones funcionales y de integración y 4 comprobaciones de autenticación y vencimiento. La aplicación MVC ejecutó sus controladores y vistas Razor. Las operaciones por HTTP usaron una API de prueba aislada y datos ficticios. El inventario de Postman cubre 57 combinaciones de método y ruta. Cada combinación obtuvo una respuesta satisfactoria.

## Diseño y contrato revisados

Se contrastaron el plan de ocho etapas, los apartados 2, 3, 6 y 9 de la documentación técnica vigente, la lámina de paneles, la colección de endpoints y los contratos C# de reportes y facturación. El panel administrativo conserva indicadores y gráficas, recepción tiene accesos a ingreso y cobro, y el mecánico ve sus órdenes y el catálogo OBD-II. El portal del cliente reúne el progreso, el historial de servicios y sus facturas.

El código propio comprende 17 archivos C# con 67 declaraciones de tipos documentadas y 30 archivos Razor, incluidos los parciales y los dos archivos de configuración de vistas. Se revisaron también el inicio de la aplicación, el JavaScript de interacción y las hojas de estilo propias. Chromium interpretó las mismas 228 reglas CSS de nivel superior antes y después del ajuste de formato.

## Recorrido de una misma orden por los cuatro roles

Las fechas de esta tabla pertenecen al banco de pruebas. Cada fila corresponde a un recorrido independiente en Chromium.

| Ancho | Placa | Orden | Factura | Día del reporte en Costa Rica | Total con IVA |
|---|---|---|---|---|---|
| 1440 px | F7D718 | OT-000006 | PIT-000006 | 2026-11-20 | ₡18 080,00 |
| 390 px | F7M718 | OT-000007 | PIT-000007 | 2026-11-21 | ₡18 080,00 |

| Rol | Acción y resultado esperado | Resultado obtenido en ambos tamaños |
|---|---|---|
| Recepción | Buscar la placa, recibir el vehículo y asignar el mecánico | Se creó la orden en estado Recibida con 88 100 km. La respuesta de creación de la API fue HTTP 201. |
| Mecánico | Registrar observaciones y código OBD-II, agregar un servicio y terminar la reparación | La orden pasó de En diagnóstico a En reparación y luego a Lista para entrega. El subtotal fue ₡16 000,00. |
| Recepción | Emitir la factura, cobrar el total y entregar el vehículo | La factura pasó de Pendiente a Pagada. Se registraron un pago y su solicitud inicial de correo para cada orden. La orden quedó Entregada. |
| Cliente | Abrir el historial de su placa y descargar el comprobante | El historial mostró el servicio de la orden. La descarga respondió HTTP 200 y coincidió byte por byte con el PDF servido por la API de prueba. |
| Administración | Consultar el día de la orden antes y después del pago | Antes del pago hubo una factura pendiente por ₡18 080,00 e ingresos pagados por ₡0,00. Después hubo una orden entregada, un servicio, un pago por ₡18 080,00 y cero facturas pendientes. |

## Administración y conciliación de reportes

- El umbral de aviso en días conservó el valor 21 después de guardar y recargar la configuración. Se comprobó el conflicto de edición simultánea y la creación, edición e inactivación de usuarios y catálogos.
- Administración y recepción consultaron reportes. Mecánico y cliente recibieron HTTP 403 por acceso directo. También se probó el aislamiento entre cuentas de cliente y entre órdenes asignadas a distintos mecánicos.
- La pantalla se comparó con los cinco JSON del mismo intervalo. Las órdenes se agruparon por su estado actual y fecha de creación. En reparaciones, las líneas repetidas del mismo servicio en una orden entregada contaron una vez y los repuestos quedaron fuera del recuento.
- Un caso independiente usó ambos límites de la medianoche de Costa Rica, una factura anulada y un pago reconocido. El resultado esperado y obtenido fue de tres comprobantes vigentes por ₡375,00, un pago por ₡200,00 y dos facturas pendientes en orden de emisión.
- Se probaron fechas ausentes, ilegibles, invertidas y el límite inclusivo de doce meses con un 29 de febrero. Las tarjetas **Órdenes de trabajo** e **Ingresos cobrados** abrieron la sección y el período que mostraba el panel.

## Sesiones, validaciones y accesibilidad

El servicio de autenticación del proyecto y ASP.NET Core Identity se ejecutaron con un almacén de usuarios en memoria. Cinco credenciales incorrectas bloquearon la cuenta durante diez minutos y, al vencer el bloqueo, las credenciales válidas permitieron entrar. Un reloj controlado comprobó que la sesión MVC era válida inmediatamente antes de los 60 minutos y que vencía en el instante previsto. El portal también reaccionó a la revocación durante su actualización automática.

El cobro simultáneo del mismo comprobante produjo un solo pago y una sola solicitud inicial de correo. Se comprobó el rechazo de una referencia de tarjeta ausente, de una entrega antes del pago y de formularios sin token antifalsificación. El reenvío tras un correo fallido conservó el pago previo. Los formularios y pantallas mostraron los errores 400, 401, 403, 404 y 409 en los casos previstos.

En las dos resoluciones se activaron enlaces y botones con el teclado. La tecla Tab, el enlace **Ir al contenido** y la tecla Enter permitieron llegar al primer filtro del reporte. Los campos de las pantallas de cierre tenían etiqueta, el menú móvil se cerró con Escape y los cuatro roles completaron el recorrido sin desplazamiento horizontal de la página ni excepciones de JavaScript.

## Tiempos de referencia

Mediciones HTTP locales hasta recibir el HTML, con la API de prueba en la misma máquina. El primer acceso de recepción tras arrancar el proceso tomó 451,1 ms, incluida la carga del formulario, el envío de credenciales y la apertura del panel. La tabla muestra el percentil 95 de 12 observaciones posteriores por operación.

| Operación | p95 local | Meta del plan |
|---|---:|---:|
| Acceso y apertura del panel | 16,4 ms | 2 s |
| Búsqueda por placa | 5,6 ms | 2 s |
| Historial del vehículo | 2,1 ms | 2 s |
| Cinco reportes para doce meses | 7,4 ms | 5 s |

## Aceptación en Azure

La API de pruebas permanece configurada en `appsettings.json`. La consulta de lectura a la instancia de Azure agotó el tiempo de espera en esta revisión. El acta de Postman del 22 de noviembre de 2026 registra cinco solicitudes sin credenciales, diez comprobaciones y cero fallos. El responsable del proyecto confirmó previamente el envío de una factura por correo. Para cerrar la aceptación de esta versión web quedan tres comprobaciones en ese entorno.

1. Repetir el recorrido con cuentas de pruebas de los cuatro roles. Anotar la placa, la orden, la factura y el intervalo local utilizados. El procedimiento está en [LEEME.md](LEEME.md).
2. Comparar los cinco resultados de la pantalla con las respuestas de Postman y con `Conciliar_Reportes_Azure.sql`, incluido en `PitStop_Cierre_Azure_Postman_y_Correo.zip`. Usar las mismas fechas en la base de pruebas y registrar los tiempos de respuesta del entorno.
3. Comparar el PDF descargado con el adjunto de la factura que llegue al buzón. Registrar los segundos entre el pago y la recepción para evaluar la meta del 95 % de recepciones en 60 segundos. El estado **Enviado** documenta la aceptación por el servidor de correo.

## Correcciones incorporadas

La pantalla de reportes solicita ambas fechas cuando el usuario aplica un filtro y conserva la fecha válida si la otra debe corregirse. Los indicadores mensuales enlazan al intervalo exacto del informe. Los iconos decorativos quedan fuera del nombre accesible de sus controles, de modo que las acciones se anuncian por su texto. Los cinco reportes y los indicadores comparten el cliente HTTP y el formato de las fechas del taller.
