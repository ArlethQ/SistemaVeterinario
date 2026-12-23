-- SOLO ejecutar en una instalación SQL independiente, creada desde esquema vacío.
-- No es una migración de producción. No se copian filas reales ni certificados.
SET XACT_ABORT ON;
IF DB_NAME() <> 'VeterinariaFacturacion'
    THROW 51000,'La base demo debe llamarse VeterinariaFacturacion en su instancia exclusiva.',1;
IF OBJECT_ID('dbo.VT_DEMO_ENTORNO','U') IS NOT NULL
    THROW 51000,'El ambiente ya fue identificado. No repetir la inicialización.',1;
IF EXISTS(SELECT 1 FROM dbo.vt_usuarios) OR EXISTS(SELECT 1 FROM dbo.EMPRESA)
   OR EXISTS(SELECT 1 FROM dbo.vt_clientes) OR EXISTS(SELECT 1 FROM dbo.vt_pacientes)
   OR EXISTS(SELECT 1 FROM dbo.FACTURA) OR EXISTS(SELECT 1 FROM dbo.Usuarios)
    THROW 51000,'La base no está vacía: preparación rechazada.',1;
BEGIN TRAN;
CREATE TABLE dbo.VT_DEMO_ENTORNO(Identificador varchar(30) PRIMARY KEY CHECK(Identificador='EFORVETS_DEMO_V1'));
INSERT dbo.VT_DEMO_ENTORNO VALUES('EFORVETS_DEMO_V1');
CREATE TABLE dbo.VT_DEMO_SOLICITUD(
    Id uniqueidentifier PRIMARY KEY, Nombre nvarchar(100) NOT NULL, Correo nvarchar(150) NOT NULL,
    Veterinaria nvarchar(120) NOT NULL, CreadaUtc datetimeoffset NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    Estado varchar(16) NOT NULL CHECK(Estado IN ('PENDIENTE','INVITADA','ACTIVA','DESACTIVADA')),
    Dias int NOT NULL DEFAULT 7 CHECK(Dias IN (3,7,15)),
    Facturacion bit NOT NULL DEFAULT 1, Contabilidad bit NOT NULL DEFAULT 1,
    IdEmpresa int NULL, IdUsuario int NULL, Usuario varchar(50) NULL,
    TokenHash char(64) NULL, InvitacionVenceUtc datetimeoffset NULL, VenceUtc datetimeoffset NULL
);
CREATE INDEX IX_DEMO_CORREO ON dbo.VT_DEMO_SOLICITUD(Correo);
CREATE UNIQUE INDEX UX_DEMO_USUARIO ON dbo.VT_DEMO_SOLICITUD(IdUsuario) WHERE IdUsuario IS NOT NULL;
CREATE UNIQUE INDEX UX_DEMO_TOKEN ON dbo.VT_DEMO_SOLICITUD(TokenHash) WHERE TokenHash IS NOT NULL;
IF NOT EXISTS(SELECT 1 FROM dbo.vt_tipos_usuarios WHERE tipuser_numero=1)
BEGIN
    SET IDENTITY_INSERT dbo.vt_tipos_usuarios ON;
    INSERT dbo.vt_tipos_usuarios(tipuser_numero,tipuser_descripcion,tipuser_estado,tipuser_es_superadmin) VALUES(1,'Administrador','A',0);
    SET IDENTITY_INSERT dbo.vt_tipos_usuarios OFF;
END;
IF NOT EXISTS(SELECT 1 FROM dbo.vt_tipos_usuarios WHERE tipuser_es_superadmin=1)
BEGIN
    SET IDENTITY_INSERT dbo.vt_tipos_usuarios ON;
    INSERT dbo.vt_tipos_usuarios(tipuser_numero,tipuser_descripcion,tipuser_estado,tipuser_es_superadmin) VALUES(2,'Médico','A',0),(11,'Auxiliar','A',0),(99,'Superadministrador','A',1);
    SET IDENTITY_INSERT dbo.vt_tipos_usuarios OFF;
END;
IF NOT EXISTS(SELECT 1 FROM dbo.vt_provincias)
BEGIN
    INSERT dbo.vt_provincias(prov_descripcion,prov_region,prov_prefijo) VALUES('Pichincha','Sierra','PIC');
    DECLARE @prov int=CONVERT(int,SCOPE_IDENTITY());
    INSERT dbo.vt_ciudad(descripcion,id_provincia) VALUES('Quito',@prov);
END;
-- Catálogos mínimos ficticios (ningún registro exportado desde producción).
IF NOT EXISTS(SELECT 1 FROM dbo.CODIGOSIMPUESTOS WHERE codigo='2')
    INSERT dbo.CODIGOSIMPUESTOS(codigo,descripcion,estado) VALUES('2','IVA','A');
IF NOT EXISTS(SELECT 1 FROM dbo.PORCENTAJEIVA WHERE codigo='0')
    INSERT dbo.PORCENTAJEIVA(codigo,descripcion,Valor,estado,valorCalculo) VALUES('0','Tarifa demo 0%','0','A',0);
IF NOT EXISTS(SELECT 1 FROM dbo.FORMASDEPAGO WHERE codigo='01')
    INSERT dbo.FORMASDEPAGO(codigo,descripcionSri,descripcion,tipoVenta,tipoCompra,estado) VALUES('01','Sin utilización del sistema financiero','Efectivo',1,1,1);
COMMIT;
