/* Catálogo de costos propio (respaldo manual; el programa lo aplica solo como migración 0002). */
USE PV_MetalesAlfa;
GO
SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON;
GO
/* Migración 0002 · Catálogo de costos propio (14/dic/2026).
   Los costos de Comercial no son confiables (inventarios negativos de años). El costo para el
   descuento máximo sale de aquí: por pieza entera, con fecha de vigencia e historial. */
IF OBJECT_ID(N'dbo.pv_CostosProducto') IS NULL
CREATE TABLE dbo.pv_CostosProducto (
    IdCosto         bigint IDENTITY CONSTRAINT PK_pv_CostosProducto PRIMARY KEY,
    CodigoProducto  nvarchar(30)  NOT NULL,
    Nombre          nvarchar(255) NOT NULL,
    VigenteDesde    date          NOT NULL,
    Costo           decimal(18,6) NOT NULL CONSTRAINT CK_pv_Costos_Costo CHECK (Costo >= 0),   -- por pieza entera
    Origen          tinyint       NOT NULL,   -- 0 Copia de Comercial · 1 Excel · 2 Captura manual
    IdUsuario       int           NOT NULL,
    FechaCaptura    datetime2(0)  NOT NULL CONSTRAINT DF_pv_Costos_Fecha DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_pv_CostosProducto UNIQUE (CodigoProducto, VigenteDesde),
    CONSTRAINT CK_pv_Costos_Codigo CHECK (CodigoProducto = UPPER(CodigoProducto))
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_pv_CostosProducto_Vigente')
    CREATE INDEX IX_pv_CostosProducto_Vigente ON dbo.pv_CostosProducto (CodigoProducto, VigenteDesde DESC) INCLUDE (Costo);
GO
MERGE dbo.pv_Configuracion AS t
USING (VALUES (N'Costos.ConsiderarDesde', N'', N'Fecha (aaaa-mm-dd) desde la que se usan los costos del catálogo para el descuento máximo. Vacío = no se calcula.'))
    AS s (Clave, Valor, Descripcion)
ON t.Clave = s.Clave
WHEN NOT MATCHED THEN INSERT (Clave, Valor, Descripcion) VALUES (s.Clave, s.Valor, s.Descripcion);
GO
