/* =====================================================================
   PV Metales Alfa v4 · Verificación de columnas de Comercial (SOLO LECTURA)
   Correr en SSMS sobre la base de la empresa (adMetalesAlfa).
   Si alguna columna no existe, SQL marca el error y se corrige la consulta del POS
   antes de usarla en producción. No modifica nada.
   ===================================================================== */
USE adMetalesAlfa;
SET NOCOUNT ON;

-- 1) Columnas que usa el POS (TOP 0 = solo valida que existan)
SELECT TOP 0 CIDCLIENTEPROVEEDOR, CCODIGOCLIENTE, CRAZONSOCIAL, CRFC, CLISTAPRECIOCLIENTE, CLIMITECREDITOCLIENTE, CESTATUS, CTIPOCLIENTE FROM admClientes;
SELECT TOP 0 CIDDIRECCION, CIDCATALOGO, CTIPOCATALOGO, CTIPODIRECCION, CNOMBRECALLE, CNUMEROEXTERIOR, CNUMEROINTERIOR, CCOLONIA,
             CCODIGOPOSTAL, CMUNICIPIO, CCIUDAD, CESTADO, CPAIS, CTELEFONO1 FROM admDomicilios;
SELECT TOP 0 CIDPRODUCTO, CCODIGOPRODUCTO, CNOMBREPRODUCTO, CTIPOPRODUCTO, CPRECIO1, CPRECIO10, CIMPUESTO1, CIDUNIDADBASE,
             CSTATUSPRODUCTO, CIMPORTEEXTRA1, CIMPORTEEXTRA2, CMETODOCOSTEO FROM admProductos;
SELECT TOP 0 CIDUNIDAD, CDESPLIEGUE FROM admUnidadesMedidaPeso;
SELECT TOP 0 CIDALMACEN, CCODIGOALMACEN FROM admAlmacenes;
SELECT TOP 0 CIDCOSTOH, CIDPRODUCTO, CIDALMACEN, CFECHACOSTOH, CCOSTOH FROM admCostosHistoricos;
SELECT TOP 0 CIDCONCEPTODOCUMENTO, CCODIGOCONCEPTO FROM admConceptos;
SELECT TOP 0 CIDDOCUMENTO, CIDCONCEPTODOCUMENTO, CSERIEDOCUMENTO, CFOLIO, CREFERENCIA, CCANCELADO, CAFECTADO, CNATURALEZA,
             CPENDIENTE, CIDCLIENTEPROVEEDOR, CDESTINATARIO, CCUENTAMENSAJERIA, CPESO FROM admDocumentos;
PRINT N'✔ Todas las columnas existen.';

-- 2) Tamaño real de los campos de envío (se esperan 60)
SELECT c.name AS Columna, c.max_length AS Largo
FROM sys.columns c WHERE c.object_id = OBJECT_ID('admDocumentos') AND c.name IN ('CDESTINATARIO', 'CCUENTAMENSAJERIA', 'CREFERENCIA');

-- 3) Costo: comparar el costo que tomará el POS contra lo que muestra Comercial para 3 placas
SELECT p.CCODIGOPRODUCTO, p.CMETODOCOSTEO, x.CFECHACOSTOH, x.CCOSTOH
FROM admProductos p
OUTER APPLY (SELECT TOP 1 h.CFECHACOSTOH, h.CCOSTOH FROM admCostosHistoricos h
             JOIN admAlmacenes a ON a.CIDALMACEN = h.CIDALMACEN AND a.CCODIGOALMACEN = '1'
             WHERE h.CIDPRODUCTO = p.CIDPRODUCTO ORDER BY h.CFECHACOSTOH DESC, h.CIDCOSTOH DESC) x
WHERE p.CCODIGOPRODUCTO IN ('PL5204', 'PL5208', 'PL6210');

-- 4) Saldo de crédito: comparar contra el estado de cuenta de Comercial de un cliente conocido
DECLARE @cliente varchar(30) = 'CL0458';   -- cambiar por un cliente real
SELECT c.CCODIGOCLIENTE, c.CLIMITECREDITOCLIENTE AS Limite,
       SUM(CASE d.CNATURALEZA WHEN 0 THEN d.CPENDIENTE WHEN 1 THEN -d.CPENDIENTE ELSE 0 END) AS SaldoSegunPOS
FROM admClientes c LEFT JOIN admDocumentos d ON d.CIDCLIENTEPROVEEDOR = c.CIDCLIENTEPROVEEDOR AND d.CCANCELADO = 0 AND d.CAFECTADO = 1
WHERE c.CCODIGOCLIENTE = @cliente GROUP BY c.CCODIGOCLIENTE, c.CLIMITECREDITOCLIENTE;

-- 5) Códigos de calibre que no existen en Comercial (deberían salir 0 renglones)
SELECT v.Codigo FROM (VALUES ('PL5201'),('PL5202'),('PL5203'),('PL5204'),('PL5205'),('PL5206'),('PL5208'),('PL6210'),
    ('PL6212'),('PL6214'),('PL6216'),('PL6220'),('PL6224'),('PL6232'),('PL6240'),('PL6248'),
    ('SC01'),('SC02'),('SC03'),('SC04'),('SC05'),('SC06'),('SC08'),('SC10'),('SC12'),('SC14'),('SC16'),('SC20'),('SC24'),('SC32'),('SC40'),('SC48')) v(Codigo)
WHERE NOT EXISTS (SELECT 1 FROM admProductos p WHERE p.CCODIGOPRODUCTO = v.Codigo);

/* 7) Usuarios de Comercial para el inicio de sesión (como la v3: RepositorioAdminPAQ.dbo.CAC10000).
      Confirmar el nombre de la columna del id del usuario; el POS acepta IDUSUARIO, CIDUSUARIO, ID o IDUSER. */
SELECT c.name AS Columna, t.name AS Tipo
FROM RepositorioAdminPAQ.sys.columns c JOIN RepositorioAdminPAQ.sys.types t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'RepositorioAdminPAQ.dbo.CAC10000') ORDER BY c.column_id;
SELECT TOP 5 * FROM RepositorioAdminPAQ.dbo.CAC10000;
