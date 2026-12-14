# PV Metales Alfa v4

Migración del punto de venta VB.NET 3.6.2 a **C# .NET 10 LTS + Avalonia**, x86 (el SDK de CONTPAQi Comercial es de 32 bits).
Análisis y decisiones: `Documentacion\01_Analisis_PV_Metales_Alfa.md`. Diseños: `Disenos\`.

## Estructura

| Proyecto | Qué contiene | Estado |
|---|---|---|
| `src/MetalesAlfa.PV.Dominio` | Reglas de negocio puras: documento y partidas (IVA, descuentos), estados y roles, placas y corte, partición de remisiones, autorización por costo y crédito, direcciones | ✅ Fase 1 |
| `src/MetalesAlfa.PV.Datos` | Configuración por caja (DPAPI), creación/actualización automática de `PV_MetalesAlfa`, repositorios y lecturas de Comercial con Dapper | ✅ Fase 2 |
| `src/MetalesAlfa.PV.Comercial` | SDK `MGWServicios.dll` en hilo dedicado, exportación sin duplicados por referencia `PV4-folio` | ✅ Fase 2 (falta probar con el SDK real) |
| `src/MetalesAlfa.PV.App` | Pantallas Avalonia 1920×1080, temas claro/oscuro/alto contraste | ⏳ Fase 3 |
| `tests/MetalesAlfa.PV.Dominio.Pruebas` | Pruebas xUnit del dominio | ✅ 47 pruebas |
| `tests/MetalesAlfa.PV.Integracion.Pruebas` | Migraciones, repositorios y consultas contra SQL Server real; exportador con SDK simulado | ✅ 14 pruebas |
| `sql/01_Crear_PV_MetalesAlfa.sql` + `sql/02_CatalogoCostos.sql` | Respaldo manual del esquema (el programa lo aplica solo) | ✅ probado en SQL 2022 |
| `sql/90_Verificar_Comercial.sql` | Verifica en el servidor real las columnas de Comercial que lee el POS (solo lectura) | Para correr en SSMS |

## Comandos

```
dotnet build PVMetalesAlfa.sln
dotnet test
```

Las pruebas de integración se saltan si no existe la variable `PV_PRUEBAS_SQL`. Para correrlas contra tu SQL local
(crean y borran una base temporal `PV_Pruebas_…`; no tocan `adMetalesAlfa`):

```
set PV_PRUEBAS_SQL=Server=localhost\COMPAC;User Id=sa;Password=***;TrustServerCertificate=true
dotnet test
```

La aplicación (fase 3) se compila como **x86** porque el SDK de Comercial es de 32 bits.

## Reglas que no se negocian

* Porcentajes siempre como fracción (0.16 = 16 %).
* Dinero en `decimal`, redondeo al centavo con `MidpointRounding.AwayFromZero`.
* A Comercial se escribe solo por SDK; SQL directo solo para leer.
* Un documento no se exporta sin folio; la referencia `PV4-{folio}` evita duplicados al reintentar.

## Costos y venta por fracción de pieza
- Precio y costo en Comercial son **por pieza entera**. Lámina/placa/perfil se venden en fracción: `piezas = kg ÷ kg por pieza` (Importe extra 1), 6 decimales.
- El costo para el descuento máximo sale del **catálogo propio** `pv_CostosProducto` (código, nombre, fecha, costo), no de Comercial.
  Carga inicial: copia de los costos actuales de Comercial; luego Excel (Código, Nombre, Fecha, Costo) o captura manual.
  Solo se consideran a partir de `Costos.ConsiderarDesde`; sin esa fecha o con costo 0 → "sin costo".
