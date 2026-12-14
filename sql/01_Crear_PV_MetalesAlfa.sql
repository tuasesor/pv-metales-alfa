/* =====================================================================
   PV Metales Alfa v4 · Base propia del punto de venta
   Del Ángel Tecnologías Informáticas · Fase 1 · 14/dic/2026
   - Base separada de la empresa de Comercial (decisión B: no se mezclan tablas pv_ en adMetalesAlfa).
   - Porcentajes SIEMPRE como fracción (0.16 = 16 %) → corrige H2.
   - Comercial solo se lee por SQL; toda escritura a Comercial va por SDK.
   - Script idempotente: se puede correr varias veces.
   ===================================================================== */
IF DB_ID(N'PV_MetalesAlfa') IS NULL CREATE DATABASE PV_MetalesAlfa;
GO
USE PV_MetalesAlfa;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------- Configuración general (todo lo que no es la conexión) ---------- */
IF OBJECT_ID(N'dbo.pv_Configuracion') IS NULL
CREATE TABLE dbo.pv_Configuracion (
    Clave        nvarchar(60)  NOT NULL CONSTRAINT PK_pv_Configuracion PRIMARY KEY,
    Valor        nvarchar(400) NOT NULL,
    Descripcion  nvarchar(200) NULL
);
GO
MERGE dbo.pv_Configuracion AS t
USING (VALUES
    (N'IVA.Origen',              N'Fijo',  N'Fijo | Empresa | Cliente | Producto'),
    (N'IVA.TasaFija',            N'0.16',  N'Fracción: 0.16 = 16 %'),
    (N'Remision.Tope',           N'2000',  N'Tope por remisión, CON IVA'),
    (N'Almacen.Codigo',          N'1',     N'Almacén de venta'),
    (N'Placas.MermaPorOmision',  N'0',     N'Fracción'),
    (N'Cliente.PublicoGeneral',  N'XAX2025PC', N'Código del cliente Público en General'),
    (N'Cliente.CPPublicoGeneral',N'82050', N'CP fiscal de Público en General'),
    (N'Comercial.Empresa',       N'adMetalesAlfa', N'Base de la empresa en Comercial')
) AS s (Clave, Valor, Descripcion)
ON t.Clave = s.Clave
WHEN NOT MATCHED THEN INSERT (Clave, Valor, Descripcion) VALUES (s.Clave, s.Valor, s.Descripcion);
GO

/* ---------- Cajas (4 en la misma red) ---------- */
IF OBJECT_ID(N'dbo.pv_Cajas') IS NULL
CREATE TABLE dbo.pv_Cajas (
    IdCaja         int IDENTITY CONSTRAINT PK_pv_Cajas PRIMARY KEY,
    Clave          nvarchar(20)  NOT NULL CONSTRAINT UQ_pv_Cajas_Clave UNIQUE,
    Nombre         nvarchar(60)  NOT NULL,
    Impresora      nvarchar(200) NULL,          -- ticket ESC/POS opcional por caja
    ImprimeTicket  bit NOT NULL CONSTRAINT DF_pv_Cajas_Imprime DEFAULT 0,
    Activa         bit NOT NULL CONSTRAINT DF_pv_Cajas_Activa DEFAULT 1
);
GO
MERGE dbo.pv_Cajas AS t
USING (VALUES (N'CAJA-01',N'Mostrador 1'),(N'CAJA-02',N'Mostrador 2'),(N'CAJA-03',N'Mostrador 3'),(N'CAJA-04',N'Mostrador 4')) AS s (Clave, Nombre)
ON t.Clave = s.Clave
WHEN NOT MATCHED THEN INSERT (Clave, Nombre) VALUES (s.Clave, s.Nombre);
GO

/* ---------- Usuarios: id de usuario de Comercial → rol y agente ---------- */
IF OBJECT_ID(N'dbo.pv_Usuarios') IS NULL
CREATE TABLE dbo.pv_Usuarios (
    IdUsuarioComercial int          NOT NULL CONSTRAINT PK_pv_Usuarios PRIMARY KEY,
    Usuario            nvarchar(30) NOT NULL,
    Rol                tinyint      NOT NULL CONSTRAINT CK_pv_Usuarios_Rol CHECK (Rol IN (0,1,2)), -- 0 Cajero, 1 Supervisor, 2 Administrador
    CodigoAgente       nvarchar(30) NULL,
    Activo             bit NOT NULL CONSTRAINT DF_pv_Usuarios_Activo DEFAULT 1
);
-- SUPERVISOR siempre existe en Comercial y entra como Administrador aunque no esté aquí.
GO

/* ---------- Conceptos de Comercial (antes RelDoctoPV.xml) ---------- */
IF OBJECT_ID(N'dbo.pv_ConceptosComercial') IS NULL
CREATE TABLE dbo.pv_ConceptosComercial (
    TipoDocumento  tinyint      NOT NULL,   -- 0 Cotización, 1 Remisión, 2 Factura
    Credito        bit          NOT NULL,
    CodigoConcepto nvarchar(30) NOT NULL,
    Serie          nvarchar(11) NOT NULL,
    Nombre         nvarchar(60) NOT NULL,
    CONSTRAINT PK_pv_ConceptosComercial PRIMARY KEY (TipoDocumento, Credito)
);
GO
MERGE dbo.pv_ConceptosComercial AS t
USING (VALUES
    (0, 0, N'810', N'COT', N'Cotizacion Contado'),
    (0, 1, N'811', N'COTB', N'Cotizacion Credito'),
    (1, 0, N'820', N'RCO', N'Remision Contado'),
    (1, 1, N'821', N'RCR', N'Remision Credito'),
    (2, 0, N'801', N'A', N'Factura Contado'),
    (2, 1, N'802', N'B', N'Factura Credito')
) AS s (TipoDocumento, Credito, CodigoConcepto, Serie, Nombre)
ON t.TipoDocumento = s.TipoDocumento AND t.Credito = s.Credito
WHEN NOT MATCHED THEN INSERT VALUES (s.TipoDocumento, s.Credito, s.CodigoConcepto, s.Serie, s.Nombre);
GO

/* ---------- Catálogos de corte (antes Calibres.xml) ---------- */
IF OBJECT_ID(N'dbo.pv_Materiales') IS NULL
CREATE TABLE dbo.pv_Materiales (
    IdMaterial      int IDENTITY CONSTRAINT PK_pv_Materiales PRIMARY KEY,
    Clave           nvarchar(20)  NOT NULL CONSTRAINT UQ_pv_Materiales_Clave UNIQUE,
    Nombre          nvarchar(60)  NOT NULL,
    FactorKgM2Por16 decimal(9,4)  NOT NULL CONSTRAINT DF_pv_Materiales_Factor DEFAULT 12.5, -- editable (12.5, 12.46…)
    Merma           decimal(9,6)  NOT NULL CONSTRAINT DF_pv_Materiales_Merma DEFAULT 0,     -- fracción
    Activo          bit NOT NULL CONSTRAINT DF_pv_Materiales_Activo DEFAULT 1,
    CONSTRAINT CK_pv_Materiales_Clave CHECK (Clave = UPPER(Clave))
);
GO
IF NOT EXISTS (SELECT 1 FROM dbo.pv_Materiales WHERE Clave = N'ACERO')
    INSERT dbo.pv_Materiales (Clave, Nombre) VALUES (N'ACERO', N'Acero al carbón A36');
GO

IF OBJECT_ID(N'dbo.pv_TiposCorte') IS NULL
CREATE TABLE dbo.pv_TiposCorte (
    IdTipoCorte  int IDENTITY CONSTRAINT PK_pv_TiposCorte PRIMARY KEY,
    Clave        nvarchar(20) NOT NULL CONSTRAINT UQ_pv_TiposCorte_Clave UNIQUE,
    Nombre       nvarchar(60) NOT NULL,
    Formula      tinyint      NOT NULL,     -- 0 (L1+L2)×piezas · 1 Diámetro×π×piezas · 2 Por pieza
    Activo       bit NOT NULL CONSTRAINT DF_pv_TiposCorte_Activo DEFAULT 1
);
GO
MERGE dbo.pv_TiposCorte AS t
USING (VALUES (N'RECTO', N'Corte recto', 0), (N'CIRCULAR', N'Corte de rueda', 1), (N'PIEZA', N'Por pieza', 2)) AS s (Clave, Nombre, Formula)
ON t.Clave = s.Clave
WHEN NOT MATCHED THEN INSERT (Clave, Nombre, Formula) VALUES (s.Clave, s.Nombre, s.Formula);
GO

IF OBJECT_ID(N'dbo.pv_Calibres') IS NULL
CREATE TABLE dbo.pv_Calibres (
    IdCalibre          int IDENTITY CONSTRAINT PK_pv_Calibres PRIMARY KEY,
    IdMaterial         int NOT NULL CONSTRAINT FK_pv_Calibres_Material REFERENCES dbo.pv_Materiales (IdMaterial),
    Dieciseisavos      int NOT NULL,                 -- id del XML: 4 = 1/4"
    Texto              nvarchar(20) NOT NULL,
    CodigoProducto     nvarchar(30) NOT NULL,        -- producto en Comercial (mayúsculas)
    CodigoServicio     nvarchar(30) NOT NULL,        -- servicio de corte en Comercial
    MedidaMinimaCorte  decimal(9,3) NOT NULL CONSTRAINT DF_pv_Calibres_Medida DEFAULT 0.20,
    SePuedePartir      bit NOT NULL CONSTRAINT DF_pv_Calibres_Partir DEFAULT 1,
    Activo             bit NOT NULL CONSTRAINT DF_pv_Calibres_Activo DEFAULT 1,
    CONSTRAINT UQ_pv_Calibres UNIQUE (IdMaterial, Dieciseisavos),
    CONSTRAINT CK_pv_Calibres_Codigos CHECK (CodigoProducto = UPPER(CodigoProducto) AND CodigoServicio = UPPER(CodigoServicio))
);
GO
/* Importado de Calibres.xml (16 calibres). Corregidos: "Pl5201" → PL5201 y "P6210" → PL6210 (confirmado 14/dic). */
DECLARE @acero int = (SELECT IdMaterial FROM dbo.pv_Materiales WHERE Clave = N'ACERO');
MERGE dbo.pv_Calibres AS t
USING (VALUES
    (1, N'1/16"', N'PL5201', N'SC01', 0.20, 1),
    (2, N'1/8"', N'PL5202', N'SC02', 0.20, 1),
    (3, N'3/16"', N'PL5203', N'SC03', 0.20, 1),
    (4, N'1/4"', N'PL5204', N'SC04', 0.20, 1),
    (5, N'5/16"', N'PL5205', N'SC05', 0.20, 1),
    (6, N'3/8"', N'PL5206', N'SC06', 0.20, 1),
    (8, N'1/2"', N'PL5208', N'SC08', 0.20, 1),
    (10, N'5/8"', N'PL6210', N'SC10', 0.20, 1),
    (12, N'3/4"', N'PL6212', N'SC12', 0.20, 1),
    (14, N'7/8"', N'PL6214', N'SC14', 0.20, 1),
    (16, N'1"', N'PL6216', N'SC16', 0.20, 1),
    (20, N'1 1/4"', N'PL6220', N'SC20', 0.20, 1),
    (24, N'1 1/2"', N'PL6224', N'SC24', 0.20, 1),
    (32, N'2"', N'PL6232', N'SC32', 0.20, 1),
    (40, N'2 1/2"', N'PL6240', N'SC40', 0.20, 1),
    (48, N'3"', N'PL6248', N'SC48', 0.20, 1)
) AS s (Dieciseisavos, Texto, CodigoProducto, CodigoServicio, MedidaMinimaCorte, SePuedePartir)
ON t.IdMaterial = @acero AND t.Dieciseisavos = s.Dieciseisavos
WHEN NOT MATCHED THEN INSERT (IdMaterial, Dieciseisavos, Texto, CodigoProducto, CodigoServicio, MedidaMinimaCorte, SePuedePartir)
    VALUES (@acero, s.Dieciseisavos, s.Texto, s.CodigoProducto, s.CodigoServicio, s.MedidaMinimaCorte, s.SePuedePartir);
GO

IF OBJECT_ID(N'dbo.pv_ProductosCorte') IS NULL
CREATE TABLE dbo.pv_ProductosCorte (
    IdCalibre       int NOT NULL CONSTRAINT FK_pv_ProductosCorte_Calibre REFERENCES dbo.pv_Calibres (IdCalibre),
    IdTipoCorte     int NOT NULL CONSTRAINT FK_pv_ProductosCorte_Tipo REFERENCES dbo.pv_TiposCorte (IdTipoCorte),
    CodigoServicio  nvarchar(30) NOT NULL,
    MedidaMinima    decimal(9,3) NOT NULL CONSTRAINT DF_pv_ProductosCorte_Medida DEFAULT 0.20,
    CONSTRAINT PK_pv_ProductosCorte PRIMARY KEY (IdCalibre, IdTipoCorte)
);
GO
INSERT dbo.pv_ProductosCorte (IdCalibre, IdTipoCorte, CodigoServicio, MedidaMinima)
SELECT c.IdCalibre, t.IdTipoCorte, c.CodigoServicio, c.MedidaMinimaCorte
FROM dbo.pv_Calibres c CROSS JOIN dbo.pv_TiposCorte t
WHERE t.Clave IN (N'RECTO', N'CIRCULAR')
  AND NOT EXISTS (SELECT 1 FROM dbo.pv_ProductosCorte x WHERE x.IdCalibre = c.IdCalibre AND x.IdTipoCorte = t.IdTipoCorte);
GO

/* ---------- Documentos ---------- */
IF OBJECT_ID(N'dbo.pv_FolioDocumento') IS NULL
    CREATE SEQUENCE dbo.pv_FolioDocumento AS bigint START WITH 1 INCREMENT BY 1;
GO
IF OBJECT_ID(N'dbo.pv_Documentos') IS NULL
CREATE TABLE dbo.pv_Documentos (
    IdDocumento           bigint IDENTITY CONSTRAINT PK_pv_Documentos PRIMARY KEY,
    Folio                 bigint NOT NULL CONSTRAINT UQ_pv_Documentos_Folio UNIQUE
                          CONSTRAINT DF_pv_Documentos_Folio DEFAULT (NEXT VALUE FOR dbo.pv_FolioDocumento),
    TipoDocumento         tinyint NOT NULL,                -- 0 Cot, 1 Rem, 2 Fac
    Credito               bit NOT NULL,
    CodigoCliente         nvarchar(30) NOT NULL,
    ListaPrecios          tinyint NOT NULL CONSTRAINT DF_pv_Documentos_Lista DEFAULT 1,
    Caja                  nvarchar(20) NOT NULL,
    Estado                tinyint NOT NULL,                -- ver EstadoDocumento
    MotivosPendientes     tinyint NOT NULL CONSTRAINT DF_pv_Documentos_Motivos DEFAULT 0,
    NotaCaja              nvarchar(400) NULL,
    ComentarioSupervisor  nvarchar(400) NULL,
    Importe               decimal(18,2) NOT NULL,
    Descuento             decimal(18,2) NOT NULL,
    Subtotal              decimal(18,2) NOT NULL,
    Iva                   decimal(18,2) NOT NULL,
    Total                 decimal(18,2) NOT NULL,
    Kilos                 decimal(18,4) NOT NULL CONSTRAINT DF_pv_Documentos_Kilos DEFAULT 0,
    IdUsuarioCrea         int NOT NULL,
    CodigoAgente          nvarchar(30) NULL,
    FechaCrea             datetime2(0) NOT NULL CONSTRAINT DF_pv_Documentos_FechaCrea DEFAULT SYSDATETIME(),
    IdUsuarioMod          int NULL,
    FechaMod              datetime2(0) NULL,
    EquipoMod             nvarchar(60) NULL,
    ReferenciaComercial   AS (CONVERT(nvarchar(20), N'PV4-' + CONVERT(nvarchar(18), Folio))) PERSISTED,
    IdDocumentoComercial  int NULL,
    SerieComercial        nvarchar(11) NULL,
    FolioComercial        int NULL,
    UUID                  nvarchar(40) NULL,
    ErrorExportacion      nvarchar(1000) NULL,
    IdDocumentoOrigen     bigint NULL CONSTRAINT FK_pv_Documentos_Origen REFERENCES dbo.pv_Documentos (IdDocumento), -- cotización convertida o remisión partida
    Version               rowversion
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_pv_Documentos_Estado')
    CREATE INDEX IX_pv_Documentos_Estado ON dbo.pv_Documentos (Estado, Caja) INCLUDE (Folio, CodigoCliente, Total);
GO

IF OBJECT_ID(N'dbo.pv_Movimientos') IS NULL
CREATE TABLE dbo.pv_Movimientos (
    IdMovimiento        bigint IDENTITY CONSTRAINT PK_pv_Movimientos PRIMARY KEY,
    IdDocumento         bigint NOT NULL CONSTRAINT FK_pv_Movimientos_Documento REFERENCES dbo.pv_Documentos (IdDocumento) ON DELETE CASCADE,
    Renglon             int NOT NULL,
    CodigoProducto      nvarchar(30) NOT NULL,
    Descripcion         nvarchar(255) NOT NULL,
    Unidad              nvarchar(20) NOT NULL,
    Cantidad            decimal(18,6) NOT NULL,
    PrecioUnitario      decimal(18,6) NOT NULL,          -- sin IVA
    DescuentoSolicitado decimal(9,6) NOT NULL CONSTRAINT DF_pv_Mov_DescSol DEFAULT 0, -- fracción
    Descuento           decimal(9,6) NOT NULL CONSTRAINT DF_pv_Mov_Desc DEFAULT 0,    -- fracción
    TasaIva             decimal(9,6) NOT NULL,                                          -- fracción (0.16)
    Importe             decimal(18,2) NOT NULL,
    MontoDescuento      decimal(18,2) NOT NULL,
    Subtotal            decimal(18,2) NOT NULL,
    Iva                 decimal(18,2) NOT NULL,
    Total               decimal(18,2) NOT NULL,
    CostoUnitario       decimal(18,6) NULL,
    EsServicio          bit NOT NULL CONSTRAINT DF_pv_Mov_Servicio DEFAULT 0,
    SePuedePartir       bit NOT NULL CONSTRAINT DF_pv_Mov_Partir DEFAULT 0,
    Kilos               decimal(18,4) NOT NULL CONSTRAINT DF_pv_Mov_Kilos DEFAULT 0,
    Metros              decimal(18,4) NOT NULL CONSTRAINT DF_pv_Mov_Metros DEFAULT 0,
    Referencia          nvarchar(255) NULL,
    CONSTRAINT UQ_pv_Movimientos UNIQUE (IdDocumento, Renglon),
    CONSTRAINT CK_pv_Mov_Porcentajes CHECK (Descuento BETWEEN 0 AND 1 AND DescuentoSolicitado BETWEEN 0 AND 1 AND TasaIva BETWEEN 0 AND 1)
);
GO

IF OBJECT_ID(N'dbo.pv_DocumentosLog') IS NULL
CREATE TABLE dbo.pv_DocumentosLog (
    IdLog        bigint IDENTITY CONSTRAINT PK_pv_DocumentosLog PRIMARY KEY,
    IdDocumento  bigint NOT NULL CONSTRAINT FK_pv_DocumentosLog_Documento REFERENCES dbo.pv_Documentos (IdDocumento),
    Fecha        datetime2(0) NOT NULL CONSTRAINT DF_pv_DocumentosLog_Fecha DEFAULT SYSDATETIME(),
    IdUsuario    int NOT NULL,
    Equipo       nvarchar(60) NOT NULL,
    Descripcion  nvarchar(1000) NOT NULL
);
GO

/* ---------- Domicilios de entrega: catálogo por cliente, sin duplicados ---------- */
IF OBJECT_ID(N'dbo.pv_Domicilios') IS NULL
CREATE TABLE dbo.pv_Domicilios (
    IdDomicilio     bigint IDENTITY CONSTRAINT PK_pv_Domicilios PRIMARY KEY,
    CodigoCliente   nvarchar(30)  NOT NULL,
    Calle           nvarchar(100) NOT NULL,
    NumeroExterior  nvarchar(30)  NOT NULL CONSTRAINT DF_pv_Dom_NumExt DEFAULT N'',
    NumeroInterior  nvarchar(30)  NOT NULL CONSTRAINT DF_pv_Dom_NumInt DEFAULT N'',
    Colonia         nvarchar(100) NOT NULL CONSTRAINT DF_pv_Dom_Colonia DEFAULT N'',
    CodigoPostal    nchar(5)      NOT NULL,
    Municipio       nvarchar(60)  NOT NULL CONSTRAINT DF_pv_Dom_Mpio DEFAULT N'',
    Ciudad          nvarchar(60)  NOT NULL CONSTRAINT DF_pv_Dom_Ciudad DEFAULT N'',
    Estado          nvarchar(60)  NOT NULL CONSTRAINT DF_pv_Dom_Estado DEFAULT N'',
    Pais            nvarchar(60)  NOT NULL CONSTRAINT DF_pv_Dom_Pais DEFAULT N'MÉXICO',
    Telefono        nvarchar(20)  NULL,
    Ubicacion       nvarchar(400) NULL,           -- liga de Maps o coordenadas
    Llave           nvarchar(300) NOT NULL,       -- NormalizadorDireccion.Llave
    Usos            int NOT NULL CONSTRAINT DF_pv_Dom_Usos DEFAULT 0,
    UltimoUso       datetime2(0) NULL,
    CONSTRAINT UQ_pv_Domicilios UNIQUE (CodigoCliente, Llave)
);
GO

IF OBJECT_ID(N'dbo.pv_DocumentoEnvio') IS NULL
CREATE TABLE dbo.pv_DocumentoEnvio (
    IdDocumento       bigint NOT NULL CONSTRAINT PK_pv_DocumentoEnvio PRIMARY KEY
                      CONSTRAINT FK_pv_DocumentoEnvio_Documento REFERENCES dbo.pv_Documentos (IdDocumento) ON DELETE CASCADE,
    IdDomicilio       bigint NULL CONSTRAINT FK_pv_DocumentoEnvio_Domicilio REFERENCES dbo.pv_Domicilios (IdDomicilio),
    Recibe            nvarchar(60) NOT NULL,       -- Comercial: Destinatario
    Telefono          nvarchar(20) NULL,           -- Comercial: teléfono de la dirección
    Referencias       nvarchar(60) NOT NULL,       -- Comercial: Cuenta Mensajería
    PesoKg            decimal(18,4) NOT NULL,      -- Comercial: Peso del envío
    QrEnRemision      bit NOT NULL CONSTRAINT DF_pv_Envio_Qr DEFAULT 1,
    GuardarEnCliente  bit NOT NULL CONSTRAINT DF_pv_Envio_Cliente DEFAULT 0  -- desmarcado por omisión
);
GO

/* ---------- Usuario SQL de producción (plantilla; ajustar nombre y contraseña) ----------
CREATE LOGIN pv_metalesalfa WITH PASSWORD = N'<definir>';
CREATE USER pv_metalesalfa FOR LOGIN pv_metalesalfa;
ALTER ROLE db_datareader ADD MEMBER pv_metalesalfa;
ALTER ROLE db_datawriter ADD MEMBER pv_metalesalfa;
GRANT UPDATE ON SEQUENCE::dbo.pv_FolioDocumento TO pv_metalesalfa;
-- En adMetalesAlfa, CompacWAdmin y RepositorioAdminPAQ: solo db_datareader.
------------------------------------------------------------------------------------------- */
