/* Respaldo manual; el programa lo aplica solo como migración 0003. */
USE PV_MetalesAlfa;
GO
/* PL5201 (1/16") y PL5202 (1/8") no existen en Comercial (verificado 14/dic/2026 con 90_Verificar_Comercial.sql).
   Se desactivan; el Administrador los puede reactivar o cambiar de código desde el catálogo de calibres. */
UPDATE dbo.pv_Calibres SET Activo = 0 WHERE CodigoProducto IN (N'PL5201', N'PL5202');
