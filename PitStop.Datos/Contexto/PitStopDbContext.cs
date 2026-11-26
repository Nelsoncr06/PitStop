using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.Modelos;

//Clase para preparar el contexto de base de datos, llamado PitStopDbContext.
//El contexto es la clase que utilizará Entity Framework Core para conocer las entidades
//y sus configuraciones. También integrará la clase Usuario con Identity.

namespace PitStop.Datos.Contexto
{
    public class PitStopDbContext
        : IdentityDbContext<Usuario, IdentityRole<int>, int>
    {
        public PitStopDbContext(DbContextOptions<PitStopDbContext> options)
            : base(options)
        {
        }

        public DbSet<Cliente> Clientes { get; set; }

        public DbSet<Vehiculo> Vehiculos { get; set; }

        public DbSet<TipoServicio> TiposServicio { get; set; }

        public DbSet<OrdenTrabajo> OrdenesTrabajo { get; set; }

        public DbSet<OrdenDetalle> OrdenesDetalle { get; set; }

        public DbSet<CodigoOBD> CodigosOBD { get; set; }

        public DbSet<OrdenCodigoOBD> OrdenesCodigosOBD { get; set; }

        public DbSet<Factura> Facturas { get; set; }

        public DbSet<FacturaDetalle> FacturasDetalle { get; set; }

        public DbSet<Pago> Pagos { get; set; }

        public DbSet<EnvioCorreo> EnviosCorreo { get; set; }

        public DbSet<AlertaMantenimiento> AlertasMantenimiento { get; set; }

        public DbSet<Configuracion> Configuraciones { get; set; }

        public DbSet<Bitacora> Bitacoras { get; set; }

        public DbSet<IntentoEnvioCorreo> IntentosEnvioCorreo { get; set; }


        public DbSet<SesionUsuario> SesionesUsuario { get; set; }

        // Método para indicarle a Entity Framework cómo identificar y relacionar las entidades.
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<PitStop.Entidades.Modelos.Factura>(entidad =>
        {
            entidad.HasIndex(f => f.FacturaSustituidaId).IsUnique().HasFilter("[FacturaSustituidaId] IS NOT NULL");
            entidad.HasOne<PitStop.Entidades.Modelos.Factura>().WithMany().HasForeignKey(f => f.FacturaSustituidaId).OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.NoAction);
            entidad.HasOne<PitStop.Entidades.Modelos.Pago>().WithMany().HasForeignKey(f => f.PagoReconocidoId).OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.NoAction);
        });

            // D6: persistencia de sesiones para RF-01 y RN-17.
            modelBuilder.Entity<SesionUsuario>(sesion =>
            {
                sesion.ToTable("SesionesUsuario");

                sesion.HasKey(x => x.Id);

                // El servicio asignará el identificador al crear la sesión.
                sesion.Property(x => x.Id)
                    .ValueGeneratedNever();

                sesion.Property(x => x.FechaCreacionUtc)
                    .HasColumnType("datetime2");

                sesion.Property(x => x.UltimaActividadUtc)
                    .HasColumnType("datetime2");

                sesion.Property(x => x.FechaRevocacionUtc)
                    .HasColumnType("datetime2");

                sesion.HasOne<Usuario>()
                    .WithMany()
                    .HasForeignKey(x => x.UsuarioId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Identity conserva sus tipos propios (incluidos NVARCHAR y DATETIMEOFFSET).
            // Limitamos las columnas de claves compuestas para no exceder 900 bytes.
            modelBuilder.Entity<IdentityUserLogin<int>>(login =>
            {
                login.Property(x => x.LoginProvider).HasMaxLength(128);
                login.Property(x => x.ProviderKey).HasMaxLength(128);
            });

            modelBuilder.Entity<IdentityUserToken<int>>(token =>
            {
                token.Property(x => x.LoginProvider).HasMaxLength(128);
                token.Property(x => x.Name).HasMaxLength(128);
            });

            // La clave de Configuracion es el campo Clave.
            modelBuilder.Entity<Configuracion>()
                .HasKey(configuracion => configuracion.Clave);

            // Conservar el límite anterior de la clave al cambiar de NVARCHAR a VARCHAR.
            modelBuilder.Entity<Configuracion>()
                .Property(configuracion => configuracion.Clave)
                .HasMaxLength(450);

            // La llave de OrdenCodigoOBD está formada por dos campos.
            modelBuilder.Entity<OrdenCodigoOBD>()
                .HasKey(ordenCodigo => new
                {
                    ordenCodigo.OrdenId,
                    ordenCodigo.CodigoObdId
                });

            // Cada registro corresponde a una orden de trabajo.
            modelBuilder.Entity<OrdenCodigoOBD>()
                .HasOne<OrdenTrabajo>()
                .WithMany()
                .HasForeignKey(ordenCodigo => ordenCodigo.OrdenId)
                .OnDelete(DeleteBehavior.Restrict);

            // Cada registro corresponde a un código OBD del catálogo.
            modelBuilder.Entity<OrdenCodigoOBD>()
                .HasOne<CodigoOBD>()
                .WithMany()
                .HasForeignKey(ordenCodigo => ordenCodigo.CodigoObdId)
                .OnDelete(DeleteBehavior.Restrict);

            // Bloque de Código para configurar las relaciones entre clientes, vehículos, usuarios y órdenes de trabajo
            // Un cliente puede tener un usuario para ingresar al portal.
            modelBuilder.Entity<Cliente>()
                .HasOne<Usuario>()
                .WithOne()
                .HasForeignKey<Cliente>(cliente => cliente.UsuarioId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // Cada usuario asociado al portal puede pertenecer a un solo cliente.
            // El filtro permite que varios clientes no tengan usuario.
            modelBuilder.Entity<Cliente>()
                .HasIndex(cliente => cliente.UsuarioId)
                .IsUnique()
                .HasFilter("[UsuarioId] IS NOT NULL");

            // Un cliente puede tener varios vehículos.
            modelBuilder.Entity<Vehiculo>()
                .HasOne<Cliente>()
                .WithMany()
                .HasForeignKey(vehiculo => vehiculo.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);

            // Un vehículo puede tener varias órdenes de trabajo.
            modelBuilder.Entity<OrdenTrabajo>()
                .HasOne<Vehiculo>()
                .WithMany()
                .HasForeignKey(orden => orden.VehiculoId)
                .OnDelete(DeleteBehavior.Restrict);

            // La orden conserva el cliente asociado al servicio.
            modelBuilder.Entity<OrdenTrabajo>()
                .HasOne<Cliente>()
                .WithMany()
                .HasForeignKey(orden => orden.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);

            // Una orden puede tener un mecánico asignado.
            modelBuilder.Entity<OrdenTrabajo>()
                .HasOne<Usuario>()
                .WithMany()
                .HasForeignKey(orden => orden.MecanicoId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // Una orden registra el usuario que la creó.
            modelBuilder.Entity<OrdenTrabajo>()
                .HasOne<Usuario>()
                .WithMany()
                .HasForeignKey(orden => orden.CreadaPorId)
                .OnDelete(DeleteBehavior.Restrict);

            // Bloque de codigo para para configurar los vinculos de los detalles de ordenes 
            // Cada detalle pertenece a una orden de trabajo.
            modelBuilder.Entity<OrdenDetalle>()
                .HasOne<OrdenTrabajo>()
                .WithMany()
                .HasForeignKey(detalle => detalle.OrdenId)
                .OnDelete(DeleteBehavior.Restrict);

            // Un detalle puede estar asociado a un tipo de servicio.
            modelBuilder.Entity<OrdenDetalle>()
                .HasOne<TipoServicio>()
                .WithMany()
                .HasForeignKey(detalle => detalle.TipoServicioId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // Una orden puede tener varias facturas a lo largo del tiempo.
            modelBuilder.Entity<Factura>()
                .HasOne<OrdenTrabajo>()
                .WithMany()
                .HasForeignKey(factura => factura.OrdenId)
                .OnDelete(DeleteBehavior.Restrict);

            // Cada factura registra el cliente correspondiente.
            modelBuilder.Entity<Factura>()
                .HasOne<Cliente>()
                .WithMany()
                .HasForeignKey(factura => factura.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);

            // Cada factura registra el usuario que la emitió.
            modelBuilder.Entity<Factura>()
                .HasOne<Usuario>()
                .WithMany()
                .HasForeignKey(factura => factura.EmitidaPorId)
                .OnDelete(DeleteBehavior.Restrict);

            // Una factura puede contener varios detalles.
            modelBuilder.Entity<FacturaDetalle>()
                .HasOne<Factura>()
                .WithMany()
                .HasForeignKey(detalle => detalle.FacturaId)
                .OnDelete(DeleteBehavior.Restrict);

            // Una factura puede tener como máximo un pago.
            modelBuilder.Entity<Pago>()
                .HasOne<Factura>()
                .WithOne()
                .HasForeignKey<Pago>(pago => pago.FacturaId)
                .OnDelete(DeleteBehavior.Restrict);

            // Cada pago registra el usuario que lo ingresó.
            modelBuilder.Entity<Pago>()
                .HasOne<Usuario>()
                .WithMany()
                .HasForeignKey(pago => pago.RegistradoPorId)
                .OnDelete(DeleteBehavior.Restrict);

            // Bloque de Código para agregar las relaciones de envíos de correo, alertas de mantenimiento y bitácora.
            // Una factura puede tener varios registros de envío de correo.
            modelBuilder.Entity<EnvioCorreo>()
                .HasOne<Factura>()
                .WithMany()
                .HasForeignKey(envio => envio.FacturaId)
                .OnDelete(DeleteBehavior.Restrict);

            // Un vehículo puede tener varias alertas de mantenimiento.
            modelBuilder.Entity<AlertaMantenimiento>()
                .HasOne<Vehiculo>()
                .WithMany()
                .HasForeignKey(alerta => alerta.VehiculoId)
                .OnDelete(DeleteBehavior.Restrict);

            // Un tipo de servicio puede estar asociado a varias alertas.
            modelBuilder.Entity<AlertaMantenimiento>()
                .HasOne<TipoServicio>()
                .WithMany()
                .HasForeignKey(alerta => alerta.TipoServicioId)
                .OnDelete(DeleteBehavior.Restrict);

            // Un usuario puede generar varios registros de bitácora.
            modelBuilder.Entity<Bitacora>()
                .HasOne<Usuario>()
                .WithMany()
                .HasForeignKey(registro => registro.UsuarioId)
                .OnDelete(DeleteBehavior.Restrict);
            //Con estas relaciones, cada envío quedará asociado a una factura; cada alerta, a un vehículo y un tipo de servicio. Cada registro de bitácora, a un usuario. 

            // Bloque de Código para configurar los valores que no deben repetirse, como la placa de un vehiculo o el número de factura.
            // Identificación única para cada cliente.
            modelBuilder.Entity<Cliente>()
                .Property(cliente => cliente.Identificacion)
                .HasMaxLength(30);

            modelBuilder.Entity<Cliente>()
                .HasIndex(cliente => cliente.Identificacion)
                .IsUnique();

            // Placa única para cada vehículo.
            modelBuilder.Entity<Vehiculo>()
                .Property(vehiculo => vehiculo.Placa)
                .HasMaxLength(20);

            modelBuilder.Entity<Vehiculo>()
                .HasIndex(vehiculo => vehiculo.Placa)
                .IsUnique();

            // Nombre único para cada tipo de servicio.
            modelBuilder.Entity<TipoServicio>()
                .Property(servicio => servicio.Nombre)
                .HasMaxLength(150);

            modelBuilder.Entity<TipoServicio>()
                .HasIndex(servicio => servicio.Nombre)
                .IsUnique();

            // Número único para cada orden de trabajo.
            modelBuilder.Entity<OrdenTrabajo>()
                .Property(orden => orden.Numero)
                .HasMaxLength(20);

            modelBuilder.Entity<OrdenTrabajo>()
                .HasIndex(orden => orden.Numero)
                .IsUnique();

            // RF-06: el motivo de la orden admite hasta 500 caracteres.
            modelBuilder.Entity<OrdenTrabajo>()
                .Property(orden => orden.Motivo)
                .HasMaxLength(500)
                .IsRequired();

            // Código único para cada entrada del catálogo OBD.
            modelBuilder.Entity<CodigoOBD>()
                .Property(codigo => codigo.Codigo)
                .HasMaxLength(5);

            modelBuilder.Entity<CodigoOBD>()
                .HasIndex(codigo => codigo.Codigo)
                .IsUnique();

            // Número único para cada factura.
            modelBuilder.Entity<Factura>()
                .Property(factura => factura.Numero)
                .HasMaxLength(20);

            modelBuilder.Entity<Factura>()
                .HasIndex(factura => factura.Numero)
                .IsUnique();

            //Bloque de Código para definir la presición de los montos
            // Precio base de los servicios.
            modelBuilder.Entity<TipoServicio>()
                .Property(servicio => servicio.PrecioBase)
                .HasPrecision(12, 2);

            // Cantidad y precio de los detalles de orden.
            modelBuilder.Entity<OrdenDetalle>()
                .Property(detalle => detalle.Cantidad)
                .HasPrecision(12, 2);

            modelBuilder.Entity<OrdenDetalle>()
                .Property(detalle => detalle.PrecioUnitario)
                .HasPrecision(12, 2);

            // Montos y porcentaje de la factura.
            modelBuilder.Entity<Factura>()
                .Property(factura => factura.Subtotal)
                .HasPrecision(12, 2);

            modelBuilder.Entity<Factura>()
                .Property(factura => factura.PorcentajeIva)
                .HasPrecision(12, 2);

            modelBuilder.Entity<Factura>()
                .Property(factura => factura.MontoIva)
                .HasPrecision(12, 2);

            modelBuilder.Entity<Factura>()
                .Property(factura => factura.Total)
                .HasPrecision(12, 2);

            // Cantidad y montos de los detalles de factura.
            modelBuilder.Entity<FacturaDetalle>()
                .Property(detalle => detalle.Cantidad)
                .HasPrecision(12, 2);

            modelBuilder.Entity<FacturaDetalle>()
                .Property(detalle => detalle.PrecioUnitario)
                .HasPrecision(12, 2);

            modelBuilder.Entity<FacturaDetalle>()
                .Property(detalle => detalle.TotalLinea)
                .HasPrecision(12, 2);

            // Monto del pago.
            modelBuilder.Entity<Pago>()
                .Property(pago => pago.Monto)
                .HasPrecision(12, 2);

            // Bloque de Código para definir una regla importante de facturación:
            // una orden puede conservar varias facturas anuladas, pero solo puede tener una factura vigente a la vez

            // Limitar la longitud y exigir el estado de la factura.
            modelBuilder.Entity<Factura>()
                .Property(factura => factura.Estado)
                .HasMaxLength(20)
                .IsRequired();

            // Permitir únicamente los estados documentados.
            modelBuilder.Entity<Factura>()
                .ToTable("Facturas", tabla => tabla.HasCheckConstraint(
                    "CK_Facturas_Estado",
                    "[Estado] IN (N'Pendiente', N'Pagada', N'Anulada')"
                ));

            // Los filtros usan literales VARCHAR, igual que la columna Estado.
            // Permitir solo una factura no anulada por orden.
            modelBuilder.Entity<Factura>()
                .HasIndex(factura => factura.OrdenId)
                .IsUnique()
                .HasFilter("[Estado] <> 'Anulada'");

            //Bloque de Código para agregar las restricciones principales para vehículos, órdenes y sus detalles.
            //La meta de este paso es que la base de datos rechace kilómetros negativos, cantidades inválidas y más de una orden abierta para el mismo vehículo.

            // El kilometraje actual de un vehículo no puede ser negativo.
            modelBuilder.Entity<Vehiculo>()
                .ToTable("Vehiculos", tabla => tabla.HasCheckConstraint(
                    "CK_Vehiculos_KilometrajeActual",
                    "[KilometrajeActual] >= 0"
                ));

            // Configuración del estado de la orden.
            modelBuilder.Entity<OrdenTrabajo>()
                .Property(orden => orden.Estado)
                .HasMaxLength(30)
                .IsRequired();

            // Estados permitidos y kilometraje de ingreso.
            modelBuilder.Entity<OrdenTrabajo>()
                .ToTable("OrdenesTrabajo", tabla =>
                {
                    tabla.HasCheckConstraint(
                        "CK_OrdenesTrabajo_Estado",
                        "[Estado] IN (N'Recibida', N'En diagnóstico', " +
                        "N'En reparación', N'Lista para entrega', " +
                        "N'Entregada', N'Cancelada')"
                    );

                    tabla.HasCheckConstraint(
                        "CK_OrdenesTrabajo_KmIngreso",
                        "[KmIngreso] >= 0"
                    );
                });

            // Un vehículo solo puede tener una orden abierta.
            modelBuilder.Entity<OrdenTrabajo>()
                .HasIndex(orden => orden.VehiculoId)
                .IsUnique()
                .HasFilter(
                    "[Estado] <> 'Entregada' AND [Estado] <> 'Cancelada'"
                );

            // Los detalles deben tener cantidad positiva y precio no negativo.
            modelBuilder.Entity<OrdenDetalle>()
                .ToTable("OrdenesDetalle", tabla =>
                {
                    tabla.HasCheckConstraint(
                        "CK_OrdenesDetalle_Cantidad",
                        "[Cantidad] > 0"
                    );

                    tabla.HasCheckConstraint(
                        "CK_OrdenesDetalle_PrecioUnitario",
                        "[PrecioUnitario] >= 0"
                    );
                });

            //Bloque de código para configurar reglas para tipos de servicio, detalles de orden y códigos OBD.

            // Limitar la longitud de la categoría del servicio.
            modelBuilder.Entity<TipoServicio>()
                .Property(servicio => servicio.Categoria)
                .HasMaxLength(20)
                .IsRequired();

            // Reglas del catálogo de tipos de servicio.
            modelBuilder.Entity<TipoServicio>()
                .ToTable("TiposServicio", tabla =>
                {
                    tabla.HasCheckConstraint(
                        "CK_TiposServicio_Categoria",
                        "[Categoria] IN (N'Preventivo', N'Correctivo')"
                    );

                    tabla.HasCheckConstraint(
                        "CK_TiposServicio_PrecioBase",
                        "[PrecioBase] >= 0"
                    );

                    tabla.HasCheckConstraint(
                        "CK_TiposServicio_IntervaloKm",
                        "[IntervaloKm] IS NULL OR [IntervaloKm] > 0"
                    );

                    tabla.HasCheckConstraint(
                        "CK_TiposServicio_IntervaloMeses",
                        "[IntervaloMeses] IS NULL OR [IntervaloMeses] > 0"
                    );

                    tabla.HasCheckConstraint(
                        "CK_TiposServicio_IntervaloPreventivo",
                        "[Categoria] <> N'Preventivo' " +
                        "OR [IntervaloKm] IS NOT NULL " +
                        "OR [IntervaloMeses] IS NOT NULL"
                    );
                });

            // Limitar la longitud del tipo de detalle.
            modelBuilder.Entity<OrdenDetalle>()
                .Property(detalle => detalle.Tipo)
                .HasMaxLength(20)
                .IsRequired();

            // Un detalle de orden debe ser servicio o repuesto.
            modelBuilder.Entity<OrdenDetalle>()
                .ToTable("OrdenesDetalle", tabla => tabla.HasCheckConstraint(
                    "CK_OrdenesDetalle_Tipo",
                    "[Tipo] IN (N'Servicio', N'Repuesto')"
                ));

            // Limitar la longitud de la gravedad del código OBD.
            modelBuilder.Entity<CodigoOBD>()
                .Property(codigo => codigo.Gravedad)
                .HasMaxLength(10)
                .IsRequired();

            // Gravedades permitidas en el catálogo OBD.
            modelBuilder.Entity<CodigoOBD>()
                .ToTable("CodigosOBD", tabla => tabla.HasCheckConstraint(
                    "CK_CodigosOBD_Gravedad",
                    "[Gravedad] IN (N'Baja', N'Media', N'Alta')"
                ));

            //Bloque de Código para configurar las reglas básicas de pagos y seguimiento del correo.

            // Limitar la longitud del método de pago.
            modelBuilder.Entity<Pago>()
                .Property(pago => pago.Metodo)
                .HasMaxLength(20)
                .IsRequired();

            // Reglas básicas de los pagos.
            modelBuilder.Entity<Pago>()
                .ToTable("Pagos", tabla =>
                {
                    tabla.HasCheckConstraint(
                        "CK_Pagos_Metodo",
                        "[Metodo] IN (N'Efectivo', N'Tarjeta', N'Transferencia')"
                    );

                    tabla.HasCheckConstraint(
                        "CK_Pagos_Referencia",
                        "[Metodo] = N'Efectivo' OR " +
                        "([Referencia] IS NOT NULL " +
                        "AND LEN(LTRIM(RTRIM([Referencia]))) > 0)"
                    );
                });

            // Limitar la longitud del estado del envío.
            modelBuilder.Entity<EnvioCorreo>()
                .Property(envio => envio.Estado)
                .HasMaxLength(20)
                .IsRequired();

            // Reglas básicas del seguimiento de correo.
            modelBuilder.Entity<EnvioCorreo>()
                .ToTable("EnviosCorreo", tabla =>
                {
                    tabla.HasCheckConstraint(
                        "CK_EnviosCorreo_Estado",
                        "[Estado] IN (N'Pendiente', N'Enviado', N'Fallido')"
                    );

                    tabla.HasCheckConstraint(
                        "CK_EnviosCorreo_Intentos",
                        "[Intentos] >= 0"
                    );
                });

            // Bloque de Código para definir que cada cuenta debe tener un correo y este debe ser único.
            // Esto es importante para la seguridad y la comunicación con los usuarios.

            // Cada usuario debe tener correo.
            modelBuilder.Entity<Usuario>()
                .Property(usuario => usuario.Email)
                .HasMaxLength(256)
                .IsRequired();

            // Identity utilizará el correo normalizado para búsquedas.
            modelBuilder.Entity<Usuario>()
                .Property(usuario => usuario.NormalizedEmail)
                .HasMaxLength(256)
                .IsRequired();

            // No permitir correos normalizados duplicados.
            modelBuilder.Entity<Usuario>()
                .HasIndex(usuario => usuario.NormalizedEmail)
                .IsUnique();

            // Cada usuario de PitStop debe tener una contraseña protegida.
            // La contraseña se guarda como hash, no como texto legible.
            modelBuilder.Entity<Usuario>()
                .Property(usuario => usuario.PasswordHash)
                .IsRequired();

            // Un envío puede tener varios intentos registrados.
            modelBuilder.Entity<IntentoEnvioCorreo>()
                .HasOne<EnvioCorreo>()
                .WithMany()
                .HasForeignKey(intento => intento.EnvioCorreoId)
                .OnDelete(DeleteBehavior.Restrict);

            // Diccionario de datos: estados permitidos para las alertas.
            modelBuilder.Entity<AlertaMantenimiento>()
                .Property(alerta => alerta.Estado)
                .HasMaxLength(20)
                .IsRequired();

            modelBuilder.Entity<AlertaMantenimiento>()
                .ToTable("AlertasMantenimiento", tabla => tabla.HasCheckConstraint(
                    "CK_AlertasMantenimiento_Estado",
                    "[Estado] IN (N'Próximo', N'Vencido', N'Cerrada')"
                ));

            // Aplicar al final, cuando todas las entidades ya están configuradas.
            ConfigurarTextosDeNegocio(modelBuilder);

        } //Final method OnModelCreating

        private static void ConfigurarTextosDeNegocio(ModelBuilder modelBuilder)
        {
            // Sección 8.2: los textos de negocio se almacenan como VARCHAR.
            // Esta lista excluye las entidades técnicas de Identity.
            var tiposDeNegocio = new[]
            {
                typeof(Cliente),
                typeof(Vehiculo),
                typeof(TipoServicio),
                typeof(OrdenTrabajo),
                typeof(OrdenDetalle),
                typeof(CodigoOBD),
                typeof(OrdenCodigoOBD),
                typeof(Factura),
                typeof(FacturaDetalle),
                typeof(Pago),
                typeof(EnvioCorreo),
                typeof(AlertaMantenimiento),
                typeof(Configuracion),
                typeof(Bitacora),
                typeof(IntentoEnvioCorreo)
            };

            foreach (var tipo in tiposDeNegocio)
            {
                var entidad = modelBuilder.Entity(tipo);

                foreach (var propiedad in entidad.Metadata.GetProperties())
                {
                    if (propiedad.ClrType == typeof(string))
                    {
                        entidad.Property(propiedad.Name).IsUnicode(false);
                    }
                }
            }

            // Nombre es propio de PitStop. Los campos heredados de Identity
            // conservan su configuración, por ejemplo Email y PasswordHash.
            modelBuilder.Entity<Usuario>()
                .Property(usuario => usuario.Nombre)
                .IsUnicode(false);
        }
    }// Final class PitStopDbContext

}
