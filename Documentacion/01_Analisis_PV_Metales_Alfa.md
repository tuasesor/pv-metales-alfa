# 🔍 Análisis técnico — PV Metales Alfa (v3.6.2, VB.NET WinForms)

> **Autor del análisis:** Claude, para Del Ángel Tecnologías Informáticas
> **Fecha:** 14/dic/2026
> **Alcance:** código fuente en `PV Metales Alfa/` (se ignoraron `bin/` y `obj/`, salvo los XML de configuración y los scripts SQL de `bin/Debug PV Metales/lolo/`).
> **Estado:** 📋 Análisis y dudas. **Todavía no se programa nada**: la migración a C# + Avalonia arranca cuando se resuelvan las preguntas de la sección 9.

---

## 0. 🧭 Resumen ejecutivo

El sistema es un **punto de venta de mostrador para una distribuidora de acero (placa, lámina, perfiles)** que captura cotizaciones, remisiones y facturas, las guarda en tablas propias (`pv_*`) dentro de la base de la empresa de CONTPAQi Comercial y luego las **exporta a Comercial con el SDK** (`MGWServicios.dll`). Lee catálogos (clientes, productos, precios, agentes, domicilios) **directamente por SQL** de las tablas `adm*`.

Lo que está bien resuelto y conviene conservar:

* ⌨️ Operación 100% por teclado (F1–F11, flechas, Supr), muy apropiada para mostrador.
* ⚖️ Captura bidireccional **cantidad ↔ kilos ↔ metros** usando `CIMPORTEEXTRA1` (kg/unidad) y `CIMPORTEEXTRA2` (m/unidad) del producto.
* 🧮 Calculadora de placas heredada del sistema Clipper (`PLACA.PRG`) con la fórmula `kg = largo_m × ancho_m × calibre(1/16") × 12.5 × piezas` (12.5 kg/m² por cada 1/16" ≈ densidad del acero 7,850 kg/m³).
* 🗂️ Mapeo configurable *tipo de documento + contado/crédito → concepto/serie de Comercial* (`RelDoctoPV.xml`).

Lo que más preocupa (detalle en la sección 6):

| # | Severidad | Hallazgo |
|---|---|---|
| H1 | 🔴 Crítica | **F10 sobre un documento nuevo** guarda, pero no actualiza el folio en pantalla: se exporta a Comercial con referencia `0` y el `UPDATE` de "enviado" se hace contra `Id_Docto = 0`. El documento interno queda como *no enviado* y **se puede volver a exportar (duplicado)**. |
| H2 | 🔴 Crítica | **Unidades de porcentaje mezcladas** (IVA como `0.16` vs `16`, descuento como `5` vs `0.05`). El IVA que se guarda en `pv_documentos`/`pv_movimientos` sale ~100 veces menor y al reabrir o cambiar lista de precios el descuento se multiplica ×100. |
| H3 | 🔴 Crítica | El **login no valida la contraseña** del SDK: el código de error de `fInicioSesionSDK` se sobrescribe con el de `fSetNombrePAQ`. |
| H4 | 🟠 Alta | Las **remisiones** se guardan con estatus 9 ("segmentado") pero la partición está desactivada (`itipo = 100`), y luego F10 las rechaza por "estado desconocido". |
| H5 | 🟠 Alta | `GestorSQL` **se traga todas las excepciones** y devuelve vacío/0; el guardado de encabezado + partidas + domicilios **no es transaccional**. |
| H6 | 🟠 Alta | Se hace **`UPDATE` directo a `admDomicilios`** de Comercial (fuera del SDK). |
| H7 | 🟡 Media | Credenciales `sa` en texto plano en `config.xml`; almacén `"1"` e IVA 16% fijos en código. |

---

## 1. 📦 Inventario del código

| Capa | Archivo | Líneas | Rol |
|---|---|---:|---|
| 🚀 Arranque | `Form1.vb` | 114 | Splash con barra de progreso → abre `frmLogin` |
| 🔐 Acceso | `frmLogin.vb`, `LoginManager.vb` | 166 + 70 | Valida config, SQL, sesión SDK, usuario en `RepositorioAdminPAQ.CAC10000`, abre empresa |
| ⚙️ Configuración | `frmConexion.vb`, `ConfiguracionSQLManager.vb` | 195 + 61 | Captura servidor/credenciales SQL, lista empresas de `CompacWAdmin.Empresas`, escribe `config.xml` |
| 🧑‍💼 Agente | `frmSeleccionarAgente.vb` | 69 | Elige vendedor (`admAgentes`, tipo 1/2, `CIMPORTEEXTRA1 = 0`) |
| 🧾 **POS principal** | `frmPVPrincipal.vb` | **2,270** | Captura, cálculos, guardado, envío SDK, PDF. Concentra ~45% de la lógica |
| 🔎 Búsquedas | `frmBuscar.vb`, `frmBuscarDocumento.vb` | 332 + 212 | Catálogo de clientes/productos; historial de documentos |
| 📐 Placas | `frmCalculoPiezas.vb`, `CalibreInfo.vb`, `PLACA.PRG` | 538 + 92 + 363 | Cálculo de kilos por medidas y calibre; agrega placa + servicio de corte |
| 💲 Precios | `frmPrecios.vb` | 166 | Cambia la lista de precios a todas las partidas |
| ٪ Descuento | `frmDescuento.vb` | 130 | Descuento % por partida |
| 🏠 Domicilios | `frmDomicilios.vb` | 102 | Edita domicilio fiscal y de envío del documento |
| 📦 Existencias | `frmExistencias.vb` | 58 | Consulta existencia con `fRegresaExistencia` (almacén 1) |
| 🗃️ Datos | `GestorSQL.vb`, `DocumentoPOSRepository.vb`, `Movimientos.vb`, `DocumentosSDK.vb` | 189 + 354 + 141 + 146 | Acceso SQL, repositorio, modelos |
| 🔌 SDK | `SDKManager.vb` | 313 | Estructuras y `Declare` de `MGWServicios.dll` |
| 🧠 Sesión | `Sesion.vb` | 17 | Variables globales de usuario/agente/equipo |

**Plataforma actual:** .NET Framework 4.5.2, WinForms, `Option Strict Off`, `AnyCPU` (corre en 32 bits por *Prefer32Bit*, requisito del SDK).

**Archivos de configuración junto al .exe:**

| Archivo | Contenido |
|---|---|
| `config.xml` | Servidor SQL, usuario/contraseña SQL, base de datos de la empresa, ruta de datos, último usuario Comercial |
| `cfginicial.xml` | Cliente por omisión (Público en General `XAX2025PC`, RFC genérico, CP 82050, lista 1, MXN) |
| `RelDoctoPV.xml` | Tipo (0 Cotización, 1 Remisión, 2 Factura) × Crédito → código de concepto y serie (COT/COTB/RCO/RCR/A/B) y formato `.rdl` |
| `Calibres.xml` | Calibre 1–48 → texto (1/16"…3"), código de placa (`PL52xx`), código de servicio de corte (`SCxx`), medida mínima de corte |

---

## 2. 🏗️ Arquitectura actual

```mermaid
flowchart LR
    subgraph PC["🖥️ Estación de mostrador (WinForms, x86)"]
        UI["Formularios<br/>(lógica + UI mezcladas)"]
        SES["Módulo Sesion<br/>(globales)"]
        XML["config.xml · cfginicial.xml<br/>RelDoctoPV.xml · Calibres.xml"]
        GSQL["GestorSQL<br/>(1 conexión compartida,<br/>errores silenciados)"]
        SDK["SDKManager<br/>(P/Invoke MGWServicios.dll)"]
    end

    subgraph SQL["🗄️ SQL Server \\COMPAC"]
        EMP[("adMetalesAlfa<br/>adm* (Comercial)<br/>+ pv_* (POS)")]
        ADM[("CompacWAdmin<br/>Empresas")]
        REPO[("RepositorioAdminPAQ<br/>CAC10000 usuarios")]
    end

    subgraph CQ["📒 CONTPAQi Comercial"]
        DLL["MGWServicios.dll<br/>(motor del SDK)"]
        PDF["Formatos .rdl → XML_SDK/*.pdf"]
    end

    UI --> GSQL
    UI --> SDK
    UI --> XML
    UI --> SES
    GSQL -- "SELECT adm*<br/>INSERT pv_*<br/>UPDATE admDomicilios ⚠️" --> EMP
    GSQL --> ADM
    GSQL --> REPO
    SDK --> DLL
    DLL --> EMP
    DLL --> PDF
```

**Problemas de diseño de fondo**

1. **Sin capas.** `frmPVPrincipal` lee y escribe directamente en los `TextBox`/`DataGridView`; el grid es la "fuente de verdad" y los importes se recalculan a partir de textos formateados (`"1,234.56"`, `"$"`, `" Kgs"`).
2. **Configuración y conexiones se recrean en cada formulario** (`New ConfiguracionSQLManager` + `New GestorSQL` + `ProbarConexion` en `frmBuscar`, `frmBuscarDocumento`, `fBuscaProdExterno`, etc.).
3. **Estado global** en el módulo `Sesion` y en etiquetas ocultas (`lblStatusDocumento.Text` se usa como variable de estado).

---

## 3. 🔄 Flujos actuales

### 3.1 Arranque y acceso

```mermaid
sequenceDiagram
    autonumber
    actor U as 👤 Vendedor
    participant S as Splash (Form1)
    participant L as frmLogin
    participant SQL as SQL Server
    participant K as SDK Comercial
    participant A as frmSeleccionarAgente
    participant P as frmPVPrincipal

    S->>L: tras 2.5 s
    L->>L: ¿existe y se lee config.xml?
    alt no existe / falla
        L->>U: abre frmConexion (servidor, sa, empresa)
    end
    L->>SQL: Probar conexión
    U->>L: usuario + contraseña
    L->>K: fInicioSesionSDK(usuario, pwd)
    L->>K: fSetNombrePAQ("CONTPAQ I COMERCIAL") ⚠️ sobrescribe el error anterior
    L->>SQL: SELECT CAC10000 WHERE CLAVE = usuario
    L->>K: fAbreEmpresa(RutaDatos)
    L->>L: guarda último usuario en config.xml
    L->>A: abre selección de agente
    A->>SQL: SELECT admAgentes (tipo 1,2; CIMPORTEEXTRA1=0)
    U->>A: elige agente
    A->>P: abre POS (Sesion.CodAgente, Equipo = MachineName)
```

### 3.2 Captura de una partida

```mermaid
flowchart TD
    A["⌨️ Código + Enter"] --> B{"¿Existe en admProductos<br/>activo?"}
    B -- No --> A
    B -- Sí --> C["Trae nombre, precio de la lista activa (CPRECIOn),<br/>kg/unidad (CIMPORTEEXTRA1), m/unidad (CIMPORTEEXTRA2)"]
    C --> D["Cantidad (6 decimales)"]
    D -- "Tab, si kg/unidad > 0" --> E["Peso total → cantidad = kg ÷ kg/unidad"]
    D -- "Tab, si m/unidad > 0" --> F["Metros totales → cantidad = m ÷ m/unidad"]
    D -- Enter --> G["Calcula: importe, desc., subtotal, IVA 16% fijo, total,<br/>kg totales, m totales"]
    E --> G
    F --> G
    G --> H["Agrega/actualiza renglón en el grid<br/>(si # ya existe = edición)"]
    H --> I["Recalcula resumen del ticket"]
```

Atajos de la pantalla principal (solo activos si el estatus es "NUEVO"):

| Tecla | Acción | Tecla | Acción |
|---|---|---|---|
| F1 | 🆕 Nuevo documento | F7 | ٪ Descuento a la partida actual |
| F2 | 🔎 Buscar documento | F8 | 💳 Alterna contado / crédito |
| F3 | 👤 Buscar cliente | F9 | 🔁 Cicla Cotización → Remisión → Factura |
| Ctrl+F3 | 🏠 Domicilios | F10 | 📤 Guardar y exportar a Comercial |
| F4 | 📦 Catálogo de productos | F11 | 💾 Guardar internamente |
| F5 | 📐 Cálculo de placas | F12 | ❌ "Cancelar" (botón visible, **sin implementar**) |
| Ctrl+F5 | 📊 Existencias | ↑ ↓ / Supr | Navegar / borrar renglón |
| F6 | 💲 Cambiar lista de precios | | |

### 3.3 Guardado (F11) y exportación (F10)

```mermaid
flowchart TD
    F11["💾 F11 Guardar"] --> V{"VerificaDatos<br/>(cliente, RFC, CP fiscal,<br/>totales > 0, partidas)"}
    V -- falla --> X1["Aviso y sale"]
    V -- ok --> T{"Tipo"}
    T -- "Remisión" --> R["Docto_Status = 9 ⚠️<br/>(partición desactivada)"]
    T -- "Cotización / Factura" --> N["Docto_Status = 1"]
    R --> INS
    N --> INS["INSERT pv_documentos → SCOPE_IDENTITY<br/>INSERT pv_movimientos ×N<br/>INSERT pv_domicilios ×2<br/>(sin transacción)"]

    F10["📤 F10 Exportar"] --> S{"Estatus"}
    S -- "0 Nuevo" --> F11b["Llama F11 ⚠️ sin refrescar folio"] --> ENV
    S -- "1 Guardado" --> ENV["Construye DocumentosSDK desde el grid"]
    S -- "2 / 3 / 9" --> X2["Rechaza"]
    ENV --> C1["Concepto/serie según RelDoctoPV.xml"]
    C1 --> C2["fAltaDocumento (afecta=1, moneda 1, sistema 255,<br/>referencia = folio POS)"]
    C2 --> C3["fAltaMovimientoCDesct ×N (almacén '1',<br/>desc.1 %, desc.1 importe)<br/>+ CTEXTOEXTRA1 / CIMPORTEEXTRA1 (peso)"]
    C3 --> C4["fEditarDocumento: razón social, peso,<br/>folio POS, equipo, usuario, destinatario, referencia"]
    C4 --> C5["Domicilio de envío del documento<br/>(UPDATE directo o fSetDatoDireccion)"]
    C5 --> C6["UPDATE pv_documentos SET status 2, Id_DoctoSDK"]
    C6 --> C7["¿PDF? → fEntregEnDiscoXML → abre XML_SDK/SerieFolio.pdf"]
```

---

## 4. 🗃️ Modelo de datos actual

### 4.1 Tablas propias (inferidas del código; los scripts en `lolo/` están desactualizados)

```mermaid
erDiagram
    pv_documentos ||--o{ pv_movimientos : "Id_Docto"
    pv_documentos ||--o{ pv_domicilios : "Id_Docto"
    pv_documentos ||--o{ pv_documentos : "IdOriginal (remisión partida)"
    pv_documentos }o--|| admDocumentos : "Id_DoctoSDK → CIDDOCUMENTO"

    pv_documentos {
        int Id_Docto PK
        datetime Fecha
        int IdTipoDoctoComercial "0 Cot / 1 Rem / 2 Fac"
        bit Credito
        int Docto_Status "0,1,2,3,9"
        int Id_DoctoSDK
        varchar Usuario
        varchar Agente
        varchar Agente_Nombre
        varchar Equipo
        varchar CodigoCliente
        varchar RazonSocial
        varchar RFC
        varchar ListaPrecios "CPRECIOn"
        decimal Importe
        decimal Descuento
        decimal Subtotal
        decimal IVA
        decimal Total
        decimal TotalPeso
        int CantPartidas
        int IdOriginal
        int NumDocto
    }
    pv_movimientos {
        int Id_Movto PK
        int Id_Docto FK
        int Num_Movto
        varchar CodProd
        decimal Cantidad
        varchar Descripcion
        decimal Precio
        decimal Importe
        decimal PorcDescuento
        decimal Descuento
        decimal Subtotal
        decimal PorcIVA
        decimal IVA
        decimal Total
        decimal Kilos
        decimal TotalKilos
        varchar TextoExtra1
        decimal Metros
        decimal TotalMetros
    }
    pv_domicilios {
        int Id_Docto FK
        int Tipo_Domicilio "0 fiscal / 1 envío"
        varchar Referencia
        varchar Destinatario
        varchar Calle
        varchar NumExt
        varchar NumInt
        varchar Colonia
        varchar CP
        varchar Ciudad
        varchar Municipio
        varchar Estado
        varchar Pais
        varchar Telefono
    }
```

> ⚠️ El script `DBPV_CREATE_TABLES.sql` no tiene `pv_domicilios` ni las columnas `Agente_Nombre`, `ListaPrecios`, `IdOriginal`, `NumDocto`, `Descuento`, `Metros`, `TotalMetros`. Los scripts `BASEDATOS.SQL` y `EXISTENCIAS.SQL` describen otro diseño (`CAT_PRODUCTOS`, `dbpv_existencias`, kardex) que el código no usa. **Necesito el esquema real** (pregunta D-3).

### 4.2 Objetos de CONTPAQi que se tocan

| Objeto | Vía | Uso |
|---|---|---|
| `admProductos` | SQL lectura | Nombre, `CPRECIO1..10`, `CIMPORTEEXTRA1` (kg/u), `CIMPORTEEXTRA2` (m/u), `CSTATUSPRODUCTO` |
| `admClientes` | SQL lectura | Código, razón social, RFC, `CLISTAPRECIOCLIENTE` (tipo 1, activos) |
| `admDomicilios` | SQL lectura **y UPDATE** ⚠️ | Domicilios fiscal/envío del cliente; domicilio del documento (`CTIPOCATALOGO = 3`) |
| `admAgentes` | SQL lectura | Agentes de venta (tipo 1, 2) con `CIMPORTEEXTRA1 = 0` |
| `admParametros` | SQL lectura | Nombres de las 10 listas de precios |
| `admDocumentos`, `admConceptos` | SQL lectura | Serie, folio y concepto para el historial |
| `CompacWAdmin.Empresas` | SQL lectura | Lista de empresas en `frmConexion` |
| `RepositorioAdminPAQ.CAC10000` | SQL lectura | Valida que el usuario exista |
| SDK | P/Invoke | `fInicioSesionSDK`, `fSetNombrePAQ`, `fAbreEmpresa`, `fAltaDocumento`, `fAltaMovimientoCDesct`, `fEditarMovimiento/fSetDatoMovimiento/fGuardaMovimiento`, `fEditarDocumento/fSetDatoDocumento/fGuardaDocumento`, `fInsertaDireccion/fSetDatoDireccion/fGuardaDireccion`, `fBuscarIdDocumento`, `fLeeDatoDocumento`, `fEntregEnDiscoXML`, `fRegresaExistencia`, `fTerminaSDK` |

### 4.3 Estados del documento (actual)

```mermaid
stateDiagram-v2
    [*] --> Nuevo: F1 / arranque
    Nuevo --> Guardado: F11 (cot./fac.)
    Nuevo --> Segmentado: F11 (remisión) ⚠️
    Nuevo --> Guardado: F10 paso 1
    Guardado --> Enviado: F10 → SDK ok
    Segmentado --> Segmentado: F10 rechaza
    Enviado --> [*]
    note right of Guardado
        Un documento guardado ya no se puede editar:
        todas las teclas se bloquean si status ≠ 0
    end note
    note left of Enviado
        "Cancelado" (3) existe en el código
        pero nunca se asigna
    end note
```

---

## 5. 🧮 Reglas de negocio identificadas

| Regla | Dónde | Detalle |
|---|---|---|
| Importe de partida | `RecalcularPreciosCaptura`, `MovimientoVenta` | importe = cant × precio; desc = importe × %desc; subtotal = importe − desc; IVA = subtotal × 16%; total = subtotal + IVA (redondeo a 2 decimales por partida) |
| Conversión kg/m ↔ cantidad | `txtPesoTotal_KeyDown`, `txtMetrosTotal_KeyDown` | cantidad = kg_totales ÷ kg_unitario (o metros); 6 decimales |
| Placa recta | `frmCalculoPiezas.CalcularKilos` | kg = L1(m) × L2(m) × calibre × 12.5 × (1 + factor%) × piezas. El factor siempre es 0 (en Clipper estaba comentado) |
| Rueda | idem | Se cobra el cuadrado: L2 = L1 (diámetro × diámetro) |
| Servicio de corte | `CalcularPlaca` | Si ancho o largo > `MedidaCorte` del calibre → agrega servicio `SCxx` con cantidad = (largo + ancho) × piezas (recta) o diámetro × π × piezas (rueda) |
| Texto de la partida | `Recalcular` | "2 Pz Placa 1/4\" x 1.22m x 2.44m = 584.00 kg" se guarda en `TextoExtra1` |
| Concepto en Comercial | `RelDoctoPV.xml` | Cotización 810/811, Remisión 820/821, Factura 801/802 (contado/crédito) |
| Remisión partida | `DocumentoVentaService` | Partir en documentos de máximo $2,000 (incluso partiendo la cantidad de una partida). **Desactivado** |
| Cliente por omisión | `cfginicial.xml` | Público en General, lista 1 |

---

## 6. 🐞 Hallazgos detallados

| # | Sev. | Ubicación | Descripción | Efecto |
|---|---|---|---|---|
| H1 | 🔴 | `frmPVPrincipal.vb:741-750, 775, 855-867` | En F10 con estatus 0, `GuardarDocumentoF11` inserta el documento pero no pone el nuevo `Id_Docto` en `txtFolio`. `CreaDocto` usa folio 0 como referencia y `ActualizarDocumentoEnviado` hace `UPDATE … WHERE Id_Docto = 0`. Además, si F11 falla su validación, F10 **sigue** y exporta. | Documento enviado a Comercial sin traza; el registro interno queda "guardado" → **posible doble exportación**. |
| H2 | 🔴 | `frmPVPrincipal.vb:1346-1358, 1383-1391, 477-478`; `frmPrecios.vb:32-33`; `DocumentoPOSRepository.vb` (`ClonarMovimiento`) | El grid guarda `%IVA = 0.16` pero `MovimientoVenta.IVA` divide entre 100 → `IVA = subtotal × 0.0016` al guardar. El `%desc` se guarda como `5` y al reabrir/cambiar lista se multiplica ×100 → 500%. | Totales de `pv_documentos` incorrectos; descuentos erróneos tras F6 o al reabrir. Comercial recalcula su propio IVA, así que **el POS y Comercial no cuadran**. |
| H3 | 🔴 | `SDKManager.vb:300-301` | `lError = fInicioSesionSDK(...)` se sobrescribe con `lError = fSetNombrePAQ(...)`. | Cualquier contraseña es aceptada mientras el usuario exista en `CAC10000`. |
| H4 | 🟠 | `frmPVPrincipal.vb:902, 916` | Remisión → `DoctoStatus = 9` pero la rama de partición usa `itipo = 100` (nunca ocurre). F10 no tiene caso para 9. | Remisiones guardadas no se pueden exportar. |
| H5 | 🟠 | `GestorSQL.vb` | Todas las funciones atrapan la excepción, escriben un log (un archivo **por segundo**) y devuelven `DataTable` vacío / 0. Una sola `SqlConnection` compartida. `GuardarDocumento` inserta encabezado, partidas y domicilios sin transacción (existe `EjecutarDocumento` transaccional, pero no se usa). | Fallos silenciosos; documentos con partidas incompletas. |
| H6 | 🟠 | `frmPVPrincipal.vb:701-728` | `BuscaDireccionDocto` hace `UPDATE admDomicilios` directo. Solo se envía el domicilio de **envío**; el fiscal del documento no se manda. | Riesgo de corromper datos de Comercial; facturas sin el domicilio esperado. |
| H7 | 🟠 | `frmPVPrincipal.vb:1489, 1510`; `frmCalculoPiezas` | `agregaMovtoExterno(..., tipo As Boolean)` recibe 0/1/2/3 y hace `Select Case`; con `Option Strict Off`, `True` vale −1 y no coincide con `Case 1`. Además `metrosUnitario` se lee de `Kilos`. | Probable que **el servicio de corte nunca se agregue** ("Tipo inválido"). Hay que confirmarlo en uso real (pregunta N-6). |
| H8 | 🟠 | `CreaDocto` (`Finally`) | La pregunta "¿Generar PDF?" está en el `Finally`: aparece aunque el alta haya fallado. No se revisa el resultado de `fGuardaDocumento`, `fGuardaMovimiento`, `fSetDato*`. Los datos extra se toman de los `TextBox`, no del modelo. | Mensajes engañosos; documentos a medio llenar. |
| H9 | 🟡 | `config.xml`, `frmConexion` | Usuario `sa` con contraseña trivial en texto plano. | Seguridad. |
| H10 | 🟡 | varios | Almacén `"1"`, IVA 16%, moneda 1, rutas `XML_SDK` y formato `.rdl` por omisión, todo fijo en código. | Poca flexibilidad (frontera 8%, exentos, otro almacén). |
| H11 | 🟡 | `frmBuscar`, `frmBuscarDocumento` | Cargan **todos** los productos/clientes/documentos en memoria cada vez que se abren. | Lentitud creciente. |
| H12 | 🟡 | `frmPVPrincipal` | Lista de precios interpolada en el SQL (`$"... {txtListaPrecio.Text} AS PRECIO"`). | Patrón inseguro; hoy controlado, pero frágil. |
| H13 | 🟡 | `CargarDocumentoEnPantalla` | No restaura la lista de precios; un documento guardado queda bloqueado (no se puede editar ni cancelar). F12 no hace nada. | Operación limitada. |
| H14 | 🟢 | `LoginManager` | Rol fijo "Vendedor"; `pv_roles` no se usa. Valida contra `RepositorioAdminPAQ` (herencia de AdminPAQ). | Sin permisos por rol (descuentos, cancelaciones). |
| H15 | 🟢 | `ClientePOSManager` | `Moneda` no se carga de `cfginicial.xml`. | Menor. |
| H16 | 🟢 | `RegresaFolio`, `Limpiar_Domicilios`, `RecalcularTotales`, `DocumentoVentaPOS` vs `DocumentosSDK` | Código muerto y modelos duplicados (dos clases de documento con campos casi iguales). | Mantenimiento. |

---

## 7. 🏛️ Propuesta: arquitectura nueva (C# .NET 8 + Avalonia)

### 7.1 Solución

```mermaid
flowchart TB
    subgraph APP["MetalesAlfa.Pos.Desktop (Avalonia 11, MVVM, win-x86)"]
        V["Views (.axaml)<br/>temas Claro / Oscuro / Alto contraste"]
        VM["ViewModels<br/>(CommunityToolkit.Mvvm)"]
    end
    subgraph CORE["MetalesAlfa.Pos.Domain (sin dependencias)"]
        ENT["Entidades: Documento, Partida, Domicilio,<br/>Cliente, Producto, Calibre"]
        CALC["Servicios de cálculo:<br/>Importes, Kg↔Cant↔m, Placas, Partición"]
        EST["Máquina de estados del documento"]
    end
    subgraph APPS["MetalesAlfa.Pos.Application"]
        UC["Casos de uso: CapturarPartida, Guardar,<br/>Exportar, Cancelar, Reimprimir"]
        PORTS["Interfaces: ICatalogoComercial,<br/>IDocumentoRepositorio, IExportadorComercial"]
    end
    subgraph INFRA["MetalesAlfa.Pos.Infrastructure"]
        DAP["SQL (Dapper + Microsoft.Data.SqlClient)<br/>lecturas adm* / escrituras pv_*"]
        SDKW["Adaptador SDK Comercial<br/>(P/Invoke, hilo dedicado STA)"]
        CFG["Configuración JSON + secretos cifrados (DPAPI)"]
        LOG["Serilog (archivo diario)"]
    end
    TEST["MetalesAlfa.Pos.Tests (xUnit)<br/>cálculos, estados, partición"]

    V --> VM --> UC
    UC --> ENT & CALC & EST
    UC --> PORTS
    DAP -.implementa.-> PORTS
    SDKW -.implementa.-> PORTS
    TEST --> CALC & EST
```

Decisiones propuestas (a confirmar):

* **x86 obligatorio** mientras el SDK sea de 32 bits (`<PlatformTarget>x86</PlatformTarget>`, `RuntimeIdentifier win-x86`).
* **Todas las llamadas al SDK en un solo hilo dedicado** con cola (el SDK no es *thread-safe*) para no congelar la UI.
* **Exportación idempotente:** antes de exportar se marca `Exportando`; la referencia del documento de Comercial = folio POS; si falla a la mitad, se busca por referencia antes de reintentar. Así se elimina el riesgo de duplicados (H1).
* **Escrituras a Comercial solo por SDK.** SQL directo únicamente para *leer* `adm*` y para las tablas propias.
* **Decimales en `decimal`** en todo el dominio; porcentajes siempre como **fracción** (`0.16`) internamente y formateados en la vista. Redondeo en un solo lugar.
* **Transacción** al guardar encabezado + partidas + domicilios.

### 7.2 Modelo de dominio propuesto

```mermaid
classDiagram
    class Documento {
        +int Id
        +string FolioPos
        +TipoDocumento Tipo
        +CondicionPago Condicion
        +EstadoDocumento Estado
        +DateTime Fecha
        +ClienteRef Cliente
        +AgenteRef Agente
        +string ListaPrecios
        +Domicilio Fiscal
        +Domicilio Envio
        +List~Partida~ Partidas
        +Totales Totales
        +RefComercial? Comercial
        +Auditoria Auditoria
        +AgregarPartida()
        +CambiarListaPrecios()
        +Guardar()
        +MarcarExportado()
        +Cancelar()
    }
    class Partida {
        +int Numero
        +string CodigoProducto
        +string Descripcion
        +decimal Cantidad
        +decimal Precio
        +decimal TasaDescuento
        +decimal TasaIva
        +Medidas Medidas
        +string Referencia
        +Importes Calcular()
    }
    class Medidas {
        +decimal KgPorUnidad
        +decimal MPorUnidad
        +decimal KgTotales
        +decimal MTotales
    }
    class Totales {
        +decimal Importe
        +decimal Descuento
        +decimal Subtotal
        +decimal Iva
        +decimal Total
        +decimal PesoKg
    }
    class RefComercial {
        +int IdDocumento
        +string Concepto
        +string Serie
        +int Folio
        +DateTime FechaExportacion
    }
    class CalculadoraPlaca {
        +ResultadoPlaca Calcular(calibre, forma, largo, ancho, piezas)
    }
    Documento "1" *-- "many" Partida
    Partida *-- Medidas
    Documento *-- Totales
    Documento o-- RefComercial
```

**Estados propuestos**

```mermaid
stateDiagram-v2
    [*] --> Borrador
    Borrador --> Guardado: Guardar
    Guardado --> Borrador: Editar (si no exportado)
    Guardado --> Exportando: Exportar
    Exportando --> Exportado: SDK ok
    Exportando --> ErrorExportacion: SDK falla
    ErrorExportacion --> Exportando: Reintentar (busca por referencia)
    Guardado --> Cancelado: Cancelar (con permiso)
    Exportado --> Cancelado: Cancelar en Comercial vía SDK (¿?)
    Guardado --> Partido: Remisión > tope
    Partido --> Exportado: hijos exportados
```

---

## 8. 🎨 Diseños de pantalla

Los diseños interactivos están en **`02_Disenos_Pantalla.html`** (misma carpeta): pantalla principal del POS, inicio de sesión, cálculo de placas e historial de documentos, con selector de tema **☀️ Claro / 🌙 Oscuro / ◐ Alto contraste**, grids tipo Excel con renglones alternados e iconografía en menús y etiquetas. Conservan la distribución y las teclas de función actuales para que el personal de mostrador no tenga que reaprender.

---

## 9. ❓ Preguntas para resolver antes de programar

### A. Alcance y plataforma
* **A-1.** Cuando pides "un mejor modelado con *leads*", ¿te refieres a algo distinto de la documentación y diagramas (por ejemplo, seguimiento de prospectos/clientes potenciales a partir de cotizaciones)? Si es eso, ¿qué datos y qué flujo esperas?
* **A-2.** ¿Qué versión de CONTPAQi Comercial tienen instalada (y la del SDK)? ¿El SDK sigue siendo de 32 bits en esa versión?
* **A-3.** ¿Cuántas estaciones/cajas usan el POS al mismo tiempo y todas en la misma red del servidor SQL? ¿Se necesita trabajar sin conexión?
* **A-4.** ¿Migración "big bang" (reemplazar la v3.6.2) o convivir un tiempo con ambas versiones sobre las mismas tablas `pv_*`?

### B. Datos
* **B-1.** ¿Puedo obtener el **esquema real** de `pv_documentos`, `pv_movimientos` y `pv_domicilios` (script de *Generate Scripts*) y unas filas de ejemplo? Con eso confirmo H2 (IVA ×0.01) con datos reales.
* **B-2.** ¿Las tablas `pv_*` deben seguir dentro de la base de la empresa (`adMetalesAlfa`) o prefieres una base propia (`PV_MetalesAlfa`)? Recomiendo base propia: CONTPAQi no las toca en mantenimientos y se pueden respaldar aparte.
* **B-3.** ¿Hay que migrar el historial de documentos existentes al nuevo modelo?
* **B-4.** Los scripts `BASEDATOS.SQL` y `EXISTENCIAS.SQL` (kardex/existencias propias): ¿son de otro proyecto o una idea que quieres retomar?

### C. Reglas de negocio
* **C-1.** IVA: ¿siempre 16% o debe tomarse del producto/cliente en Comercial (exentos, 0%, 8% frontera)?
* **C-2.** **Remisiones partidas en tope de $2,000:** ¿sigue siendo requisito? ¿El tope es con o sin IVA? ¿Debe partirse también la cantidad de una partida, como hace el código, o solo agrupar partidas completas? ¿Cada parte se exporta como remisión independiente?
* **C-3.** Cotización → Remisión/Factura: ¿se requiere **convertir** una cotización guardada en remisión o factura (copiar o documento relacionado en Comercial)?
* **C-4.** ¿Se debe poder **editar** un documento guardado no exportado? ¿Y **cancelar** (F12)? Si es exportado, ¿la cancelación también se hace en Comercial vía SDK?
* **C-5.** Descuentos: ¿hay un tope por rol/usuario ("Descto Autorizado" aparece en pantalla)? ¿Quién puede autorizar más?
* **C-6.** Crédito: ¿validar límite de crédito y saldo vencido del cliente antes de permitir venta a crédito?
* **C-7.** ¿Facturas se **timbran** desde el POS (`fEmitirDocumento`) o se timbran después en Comercial?
* **C-8.** Almacén: ¿siempre el "1" o depende de la estación/sucursal?
* **C-9.** El agente se elige al entrar: ¿puede cambiar por documento? ¿Qué significa `CIMPORTEEXTRA1 = 0` en agentes (activo/no bloqueado)?

### D. Cálculo de placas (N = negocio del acero)
* **N-1.** ¿El factor de merma `FA` (comentado desde Clipper) debe activarse? ¿Con qué valor por omisión?
* **N-2.** Rueda: ¿confirmas que se cobra el cuadrado (diámetro × diámetro)?
* **N-3.** Servicio de corte en placa recta: ¿la cantidad correcta es (largo + ancho) × piezas? ¿Por metro lineal de corte o por pieza?
* **N-4.** ¿Solo se manejan placas de acero (12.5 kg/m² por 1/16")? ¿Hay aluminio, inoxidable u otras densidades?
* **N-5.** ¿Se necesitan otras calculadoras (tubo, ángulo, solera, lámina por hoja)?
* **N-6.** En la versión actual, cuando la placa excede la medida de corte, ¿sí se agrega el renglón del servicio `SCxx` o sale "Tipo inválido"? (H7)

### E. Usuarios, seguridad e impresión
* **E-1.** ¿Validar usuarios contra Comercial (usuarios del SDK) y además manejar roles propios (Vendedor, Supervisor, Administrador)? ¿Qué permisos por rol?
* **E-2.** ¿Ticket de mostrador (impresora térmica) además del PDF de Comercial? ¿Formato y ancho de papel?
* **E-3.** ¿Se puede crear un usuario SQL dedicado al POS (no `sa`) con permisos mínimos?

### F. Interfaz
* **F-1.** ¿Paleta de colores o logo corporativo de Metales Alfa que deba usar, o mantengo la paleta azul acero de los diseños?
* **F-2.** ¿Resolución típica de los monitores de mostrador (1366×768, 1920×1080)? ¿Pantallas táctiles?
* **F-3.** ¿Mantener exactamente las teclas de función actuales? (Mi recomendación: sí.)

---

## 10. 🗺️ Plan sugerido (después de resolver dudas)

| Fase | Entregable |
|---|---|
| 1 | Solución .NET 8 con capas, dominio + pruebas unitarias de cálculos (importes, kg/m, placas, partición) |
| 2 | Lecturas de catálogos (clientes, productos, listas, agentes, domicilios) y esquema `pv_*` v4 con script de migración |
| 3 | Pantalla principal Avalonia con temas y captura por teclado |
| 4 | Adaptador SDK (hilo dedicado), exportación idempotente, PDF |
| 5 | Placas, precios, descuentos, domicilios, existencias, historial |
| 6 | Roles/permisos, cancelación, pruebas en paralelo con la v3.6.2 |

---

## 11. ✅ Decisiones tomadas (14/dic/2026, respuestas de José Antonio)

| Ref. | Decisión |
|---|---|
| A-1 | "Leads" = la documentación misma. No hay módulo de prospectos. |
| A-2 | El SDK es el mismo de Comercial 10 a 13 y sigue siendo de **32 bits** → la app se compila **x86**. Las funciones actuales sirven para todas esas versiones. |
| A-3 | Mínimo **4 cajas**, todas en la misma red que el servidor SQL. No se requiere trabajo sin conexión. |
| A-4 | Pendiente de aprobar la propuesta (ver 12.1). |
| B-2 | Las tablas del POS se van a una **base propia** (propuesta: `PV_MetalesAlfa`). |
| B-3 | **No** se migra el historial. |
| B-4 | Los scripts `BASEDATOS.SQL` / `EXISTENCIAS.SQL` no se retoman (diseño viejo sin uso). |
| C-1 | IVA 16% por omisión. En configuración: **origen de la tasa** = Fijo 16% / Empresa / Cliente / Producto. |
| C-2 | Remisiones con **tope de $2,000**: el sistema muestra una **simulación** de la partición; el usuario la acepta o la ajusta, sin pasar nunca del tope. Se procuran conservar **enteros** los productos de precio menor a $2,000 y partir lo menos posible (ver 12.2). |
| C-4 | Sí se edita y se cancela. Si el documento está en Comercial, se cancela **primero por SDK** y, solo si funciona, se marca cancelado en la base del POS. |
| C-5 | Descuentos con **autorización de supervisor** (ver 12.3). |
| C-6 | Validar crédito. Si se excede, se guarda internamente como *pendiente de crédito* hasta que el supervisor autorice un aumento de límite desde el propio sistema. |
| C-7 | **Ambas** opciones de timbrado: timbrar desde el POS o dejar la factura sin timbrar para hacerlo en Comercial. |
| C-8 | Almacén **siempre 1** (queda en configuración por si cambia). |
| C-9 | Agente: se reutiliza el esquema de *Remisiones_Facturas*: **usuario de Comercial → agente** en la configuración por empresa. |
| N-1 | Activar el **factor de merma** (configurable). |
| N-2 | Rueda: se cobra el cuadrado del diámetro. ✔ |
| N-3 | Servicio de corte **por pieza** (cantidad = piezas). |
| N-4 | Solo acero por ahora, pero el modelo tendrá un **catálogo de materiales** con densidad (acero 12.5 kg/m² por 1/16"). |
| N-5 | Solo la calculadora de placas por ahora; diseño extensible a otras. |
| E-1 | Permisos propios del POS ligados al **id del usuario de Comercial**. |
| E-2 | Entregable principal: PDF. Impresora de tickets **opcional por caja** (ESC/POS, como en Remisiones_Facturas). |
| E-3 | La configuración general pide servidor, usuario y contraseña de SQL (contraseña cifrada con DPAPI); en producción se usa el usuario designado, no `sa`. |
| F-1 | Paleta azul acero. |
| F-2 | Resolución mínima **1920 × 1080**; ventana con tamaño mínimo y controles anclados para que no se deforme al maximizar. |
| F-3 | Se conservan las teclas de función actuales. |

## 12. 📐 Propuestas derivadas

### 12.1 Puesta en marcha (A-4)

Como la v4 usa base propia y no migra historial, ambas versiones pueden convivir sin pisarse:

1. **Piloto:** v4 en 1 caja durante 1–2 semanas; las otras 3 siguen con la v3.6.2.
2. **Corte:** las 4 cajas pasan a la v4. La v3.6.2 queda instalada solo para **consultar** documentos viejos (se le quitan F10/F11 o se renombra el acceso).
3. Ambas escriben en Comercial con referencias distintas (la v4 usa prefijo, p. ej. `PV4-000123`), así se distingue el origen.

### 12.2 Partición de remisiones (C-2)

Entrada: partidas con su total con IVA (pendiente confirmar si el tope es con o sin IVA). Algoritmo propuesto:

1. Las partidas cuyo **precio unitario** es menor al tope se tratan como **unidades enteras**; se acomodan con *First-Fit Decreasing* (de mayor a menor) en documentos de hasta $2,000.
2. Lo que no cabe entero (precio unitario ≥ tope, o el sobrante del paso 1) se **parte por cantidad** para llenar el hueco de cada documento lo más cerca posible de $2,000.
3. Se muestra la simulación (documento por documento, con su total) y el usuario puede mover partidas o cantidades entre documentos; el sistema bloquea cualquier documento que pase del tope.

Ejemplo del usuario (lámina $1,900 + 3 candados de $500 = $3,400):

| Doc. | Partidas | Total |
|---|---|---:|
| 1 | 3 candados ($1,500) + 0.2632 lámina ($500) | $2,000.00 |
| 2 | 0.7368 lámina | $1,400.00 |

### 12.3 Descuentos con autorización (C-5)

* La caja captura y guarda la nota con estado **Pendiente de autorización**.
* El supervisor la abre en la pantalla **Autorizar descuentos**: ve cada partida con precio, **costo**, margen y el **descuento máximo** (el que deja el precio igual al costo). Puede simular por partida o global.
* Pasar del costo se permite con **advertencia** y queda en bitácora (quién, cuándo, cuánto).
* Al autorizar, el documento vuelve a *Guardado* y ya se puede exportar.

### 12.4 Aumento de crédito (C-6)

* Al exceder el límite, el documento queda **Pendiente de crédito**.
* El supervisor ve el límite, el saldo y el monto del documento, y autoriza el nuevo límite.
* El cambio de límite en Comercial se hace **por SDK** (`fBuscaCteProv` → `fEditaCteProv` → `fSetDatoCteProv("CLIMITECREDITOCLIENTE", …)` → `fGuardaCteProv`), no por `UPDATE` directo, para no romper la integridad de Comercial. La lectura del límite y del saldo sí puede ser por SQL.

### 12.5 Ejemplo del hallazgo H7 (N-6)

Captura con F5 una placa de 1/4" de 4' × 8', 2 piezas. Como mide más de 0.20 m, la calculadora regresa **dos** renglones: `SC04` (servicio de corte, tipo 1) y `PL5204` (297.68 kg, tipo 0). En la v3.6.2, `agregaMovtoExterno` recibe el tipo como `Boolean`; el 1 se convierte en `True`, que VB compara como −1, así que no coincide con `Case 1` y sale el mensaje **"Tipo inválido en movimiento externo."**. Resultado esperado del error: aparece ese aviso y en el grid solo queda la placa, **sin** el renglón del servicio de corte. Si al probarlo sí aparece `SC04`, el hallazgo se descarta.

## 13. ❓ Dudas que quedan

* **Q-1 (C-2).** ¿El tope de $2,000 es con IVA o sin IVA?
* **Q-2 (C-2).** ¿Cualquier producto se puede partir por cantidad (incluso piezas, como el candado o la lámina por hoja), o solo los que se venden por kg o metro?
* **Q-3 (C-5).** ¿Qué costo se usa para el descuento máximo: costo promedio, último costo o costo estándar de Comercial?
* **Q-4 (C-3, sin respuesta).** ¿Se debe poder **convertir** una cotización guardada en remisión o factura?
* **Q-5 (B-1).** Acceso a SQL: ver la respuesta en el hilo (Remote Control en tu PC, o script que tú ejecutas).
* **Q-6.** El agente por usuario se toma de la configuración por empresa como en *Remisiones_Facturas*. ¿Reutilizo también su login (`fAbreEmpresa`), su configuración `general.xml` + por empresa con DPAPI y su impresión ESC/POS, o prefieres todo nuevo?

---

## 14. 🗄️ Esquema real revisado en SQL (14/dic/2026, adMetalesAlfa)

Leído desde `sys.columns` en SSMS (solo lectura). Hay **4 tablas**: `pv_documentos` (32 columnas), `pv_documentos_log` (8), `pv_domicilios` (16) y `pv_movimientos` (20). No hay triggers.

| Tabla | Columnas relevantes que no estaban en los scripts |
|---|---|
| `pv_documentos` | `FECHA_MOD`, `Usuario_MOD`, `Agente_MOD`, `Agente_Nombre_MOD`, `Equipo_MOD` (auditoría de cambios, siempre NULL), `UUID` (`newid()`), `ListaPrecios nchar(20)`, `IdOriginal`, `NumDocto`, `SerieSDK varchar(20)`, `FolioSDK` |
| `pv_documentos_log` | `Id_Log`, `Id_Docto`, `Accion varchar(20)`, `Usuario`, `Agente`, `Agente_Nombre`, `Equipo`, `Fecha` → **vacía (0 registros)**, el código nunca escribe en ella |
| `pv_domicilios` | `Id_Domicilio`, `Id_Docto`, `Tipo_Domicilio`, `Referencia(120)`, `Destinatario(60)`, `Calle(100)`, `NumExt(15)`, `NumInt(10)`, `Colonia(100)`, `CP(10)`, `Ciudad(20)` ⚠️, `Municipio(50)`, `Estado(20)`, `Pais(10)`, `FECHA_REG`, `Telefono nchar(20)` |
| `pv_movimientos` | `PorcDescuento decimal(5,2)`, `PorcIVA decimal(5,2)`; importes `decimal(18,6)` |

### Datos que confirman los hallazgos

* **H2 confirmado (IVA).** En los 15 documentos más recientes `IVA / Subtotal = 0.0016` y `PorcIVA = 0.16` en las partidas. Ejemplo: documento 38, subtotal $217,602.81 → IVA guardado **$348.16** (debería ser $34,816.45). Los totales de `pv_documentos` están mal en todo el historial; los documentos enviados a Comercial sí tienen el IVA correcto porque Comercial lo recalcula.
* **H2 confirmado (descuento).** Documento 39: `PorcDescuento = 10.00` guardado como porcentaje; al reabrirlo el código lo multiplica ×100 (1,000%).
* **Volumen:** 43 documentos, 8 enviados, 2 "segmentados" (remisiones atoradas por H4), 5 partidas con descuento.
* `Ciudad varchar(20)`, `Estado varchar(20)` y `Pais varchar(10)` son cortos para nombres como "Baja California Sur" o municipios largos; en la base nueva se amplían.

## 15. ✅ Decisiones adicionales (14/dic/2026, 3:33 AM)

| Ref. | Decisión |
|---|---|
| A-4 | Aprobado: piloto en 1 caja y después corte a las 4. |
| Q-1 | Tope de $2,000 **con IVA**. |
| Q-2 | Solo se parten **láminas y placas** (productos que se cortan). Todo lo demás va entero. Si un producto de unidad entera tiene precio > $2,000, el sistema lo **sugiere** partir y el usuario decide. Prioridad: el máximo de partidas enteras. |
| Q-3 | Descuento máximo = **costo del producto** según el tipo de costo que maneje en Comercial (mayormente promedio). |
| Q-4 | Sí se puede convertir una cotización en remisión o factura. |
| Q-6 | Ver 15.1. |

### 15.1 Configuración por equipo y compartida

* En *Remisiones_Facturas* la contraseña de SQL se cifra con **DPAPI de la máquina**: solo esa PC la puede descifrar. Al abrir el sistema en otra caja se pide la conexión de nuevo.
* Propuesta para la v4, para no configurar 4 veces:
  * **Por caja (archivo local, DPAPI):** solo la conexión a SQL, la impresora de tickets y el nombre de la caja.
  * **Compartida (en la base `PV_MetalesAlfa`):** conceptos y series, usuario → agente, permisos por usuario, origen del IVA, tope de remisión, almacén, merma, materiales, calibres, rutas de PDF. Se configura una vez y todas las cajas la leen.
  * Opción **Exportar / Importar conexión** con un archivo protegido por contraseña, para instalar una caja nueva sin volver a teclear servidor y usuario.

### 15.2 Partición (actualización de 12.2)

1. Separar partidas en **divisibles** (lámina/placa, marcadas por clasificación o catálogo de materiales) y **enteras**.
2. Acomodar las unidades enteras (FFD) en documentos de hasta $2,000 con IVA.
3. Llenar el espacio libre de cada documento con fracciones de las partidas divisibles.
4. Una partida entera con precio unitario > $2,000 se marca **"se sugiere partir"**: el usuario acepta partirla o la deja como documento propio (que excede el tope, con advertencia).
5. Simulación editable antes de guardar.

**Duda nueva Q-7:** ¿cómo identifico en Comercial qué productos son lámina o placa (clasificación del producto, prefijo del código como `PL`/`LAM`, o lo marco en el catálogo del POS)?

### 15.3 Productos divisibles (Q-7, resuelta)

* **Decisión:** se pueden partir los productos registrados en el **catálogo de calibres** (código de placa). En la v4 ese catálogo vive en la base del POS con pantalla de alta/edición (id, texto, medida mínima de corte, código de producto, código de servicio) y una casilla **"Se puede partir"** para agregar láminas u otros productos.
* `Calibres.xml` actual tiene 16 calibres, todos placa (`PL52xx` / `PL62xx`). Dos códigos parecen mal capturados: `Pl5201` (minúscula) y `P6210` (¿`PL6210`?). Se validarán contra `admProductos` al importar.
* En la v3.6.2 existe `CalibreManager.GuardarCalibre`, pero ningún formulario lo llama: no hay pantalla para editar calibres; se editaba el XML a mano.

## 16. 🧱 Catálogos de corte en base de datos (propuesta, 14/dic/2026 3:55 AM)

Decisión del usuario: **migrar a la base todo lo que hoy está en XML** (`Calibres.xml`, `RelDoctoPV.xml`, `cfginicial.xml`, parte de `config.xml`) y guardar los códigos **en mayúsculas**.

```mermaid
erDiagram
    MATERIAL ||--o{ PRODUCTO_CORTE : "es de"
    CALIBRE ||--o{ PRODUCTO_CORTE : "tiene espesor"
    TIPO_CORTE ||--o{ PRODUCTO_CORTE : "se cobra con"
    MATERIAL {
        int Id PK
        string Nombre "Acero A36, Inoxidable, Aluminio"
        decimal Densidad "kg/m3 (acero 7850)"
        bool Activo
    }
    CALIBRE {
        int Id PK
        string Texto "1/4 pulg"
        decimal EspesorPulg "0.25"
        decimal EspesorMm "6.35"
        bool Activo
    }
    TIPO_CORTE {
        int Id PK
        string Nombre "Corte recto, Rueda, Oxicorte"
        string CodigoServicio "SC04 (Comercial)"
        string Formula "PorPieza / MetroLineal / Perimetro / Expresion"
        string Expresion "opcional: piezas*(ancho+largo)"
        decimal MedidaMinima "m, desde cuando se cobra"
    }
    PRODUCTO_CORTE {
        string CodigoProducto PK "PL5204 (admProductos)"
        int IdMaterial FK
        int IdCalibre FK
        int IdTipoCorte FK
        string Forma "Hoja, Placa, Rueda"
        bool SePuedePartir
        decimal FactorMerma "%"
    }
```

* **Peso:** `kg = ancho_m × largo_m × espesor_m × densidad × (1 + merma) × piezas`. Con acero (7,850 kg/m³) y 1/16" da los mismos 12.46 ≈ 12.5 kg/m² del sistema actual, pero ya sirve para otros materiales sin cambiar código. Se deja opción de usar el factor fijo 12.5 para que los kilos no cambien respecto a lo que cobran hoy.
* **Corte:** cada tipo de corte trae su fórmula. Por omisión **PorPieza** (decisión N-3). Las fórmulas predefinidas cubren casi todo; la opción *Expresión* permite una fórmula simple con variables `piezas`, `ancho`, `largo`, `diametro`, `espesor`, validada al guardar.
* **Flujo de la calculadora:** el usuario elige el **producto** (o el calibre y el sistema sugiere el producto), y de ahí salen material, espesor, tipo de corte y servicio. Ya no depende de que el calibre 4 sea siempre `PL5204`.
* **Importación inicial:** un asistente lee `Calibres.xml`, crea los calibres, un tipo de corte por cada servicio `SCxx` y liga cada `PLxxxx` con material Acero; valida los códigos contra `admProductos` y los pasa a mayúsculas.
* **Pantallas nuevas en Configuración:** Materiales · Calibres · Tipos de corte · Productos de corte (con filtro y asignación masiva de calibre/corte a varios productos).

**Decisión (3:59 AM):** el material guarda un **factor editable en kg/m² por cada 1/16"** (acero = **12.5** por omisión; el usuario puede poner 12.46 u otro). La densidad en kg/m³ se muestra solo como referencia calculada. Fórmula final: `kg = ancho × largo × (espesor ÷ 1/16") × factor × (1 + merma) × piezas`.

## 17. 👥 Roles y flujo de autorización (14/dic/2026 4:04 AM)

Configuración confirmada: **conexión por máquina; todo lo demás en la base.**

| Permiso | 🧾 Cajero | 🛡️ Supervisor | ⚙️ Administrador |
|---|:-:|:-:|:-:|
| Crear/editar tickets propios, cotizar, remisionar | ✔ | ✔ | ✔ |
| Guardar interno y enviar a revisión | ✔ | ✔ | ✔ |
| Exportar a Comercial / facturar / timbrar | ✔ (si no requiere autorización) | ✔ | ✔ |
| Aplicar o cambiar descuentos | ✖ (solo solicitar) | ✔ | ✔ |
| Pasar del costo (con advertencia) | ✖ | ✔ | ✔ |
| Autorizar crédito excedido / aumentar límite | ✖ | ✔ | ✔ |
| Ver historial de todas las cajas | Solo los suyos | ✔ | ✔ |
| Cancelar documentos | ✖ | ✔ | ✔ |
| Configuración (conceptos, catálogos de corte, usuarios, permisos, parámetros) | ✖ | ✖ | ✔ |

Los roles se asignan al **id de usuario de Comercial**. Un usuario puede tener un solo rol; se pueden ajustar permisos individuales.

```mermaid
stateDiagram-v2
    [*] --> Borrador: Cajero captura
    Borrador --> EnRevision: Cajero guarda y pide autorización (descuento o crédito)
    Borrador --> Guardado: Guardar sin pendientes
    EnRevision --> DevueltoACaja: Supervisor modifica/autoriza
    EnRevision --> Guardado: Supervisor autoriza y lo termina él
    DevueltoACaja --> Guardado: Cajero lo toma
    Guardado --> Exportando: F10
    Exportando --> Exportado
    Exportando --> ErrorExportacion
    ErrorExportacion --> Exportando: Reintentar
    Guardado --> Cancelado: Supervisor
    Exportado --> Cancelado: Supervisor (SDK primero)
```

* La bandeja **"Pendientes de autorización"** del supervisor muestra los tickets en revisión de todas las cajas; la del cajero muestra **"Devueltos a mi caja"**.
* Cada cambio del supervisor (precio, descuento, partidas, límite de crédito) queda en la bitácora del documento (`pv_documentos_log` en la base nueva) con usuario, equipo y hora.

## 18. 🚚 Datos de envío y dirección de entrega (14/dic/2026 4:46 AM)

Pestaña «7 Envío» de Comercial (captura en `img/comercial_envio.png`). Uso real que confirmó José Antonio:

| Campo en Comercial | Uso real en Metales Alfa | En el POS v4 |
|---|---|---|
| Destinatario | Quién recibe | 👤 «Recibe» |
| Número de guía | No se usa | Oculto |
| Mensajería/Transportista | No se usa | Oculto |
| **Cuenta Mensajería** | **Se usa como REFERENCIA** (es más largo que el campo Referencia de la dirección) | 📝 «Referencias de entrega» → se manda a Cuenta Mensajería |
| Número de cajas | No se usa | Oculto |
| Peso del envío | Peso total de los productos | ⚖️ Calculado (suma de kg), solo lectura |
| Teléfono (dirección) | Teléfono del pedido | 📞 «Teléfono del pedido» |
| Referencia (dirección) | Casi no se usa (es corto) | Se llena con el texto recortado |
| 📍 Pin junto al Núm. interior | Abre Google Maps con la dirección | 🗺️ Botón «Ver en mapa» + campo de ubicación (liga/coordenadas) + QR en impresión |

* Los datos de envío del documento (destinatario, cuenta mensajería, peso) se mandan con el SDK al documento (`fSetDatoDocumento` al crear/editar), y la dirección de envío del documento con las funciones de dirección del SDK. Nada por `UPDATE` directo.
* Nombres exactos de campos (`CDESTINATARIO`, `CCUENTAMENSAJERIA`, `CPESO`, y el de «Referencia» en `admDomicilios`) se confirman en SSMS antes de programar.

**Decisiones (4:54–4:56 AM):**
* Cuenta Mensajería y Referencia de dirección admiten 60 caracteres. El tope de 20 del SDK es `tDocumento.aReferencia` (referencia del documento = folio `PV4-…`), no la mensajería, que se manda con `fSetDatoDocumento("CCUENTAMENSAJERIA", …)`. Campo con contador 0/60.
* La casilla «Guardar también en el cliente de Comercial» va **desmarcada** por omisión: la mayoría son talleres que piden entrega en obra; las empresas casi siempre usan su dirección fiscal (botón «Igual a la fiscal»).
* Diseño: tablero «Datos de envío (Ctrl+F3)» en el canvas.

**Direcciones sin duplicar (5:01 AM):**
* Mientras se captura la dirección, la tabla de la izquierda se filtra sola (calle, colonia, CP o teléfono). Si hay coincidencia, aparece el aviso «Coincide con una dirección ya usada» con «Usar esa» / «Es otra».
* Para comparar se normaliza el texto: mayúsculas, sin acentos, espacios simples y abreviaturas unificadas (AV./AVENIDA, C./CALLE, NO./#), con la llave calle + núm. ext. + núm. int. + CP.
* En la base del POS, `pv_domicilios` pasa a ser un **catálogo por cliente** (una sola alta por dirección, con contador de usos y fecha del último uso). El documento guarda el `IdDomicilio` y una copia («snapshot») de lo que se mandó.
* En Comercial, cada documento lleva su propia copia de la dirección de envío (así funciona el sistema: catálogo 3 = documento). Eso no son altas duplicadas del cliente. Al cliente de Comercial solo se agrega si se marca la casilla, y antes se busca que no exista.
* Público en General: se filtra por teléfono del pedido, porque el cliente es el mismo para todos.

## 19. 🗄️ Creación y actualización de la base (14/dic/2026 5:26 AM)
* El programa crea `PV_MetalesAlfa` si no existe y aplica los cambios pendientes al iniciar (tabla `pv_VersionBase`); el script `sql\01_Crear_PV_MetalesAlfa.sql` queda como respaldo.
* En la configuración inicial se captura el **usuario SQL que designa el área de sistemas del cliente**. Si ese usuario no puede crear la base, el programa pide una sola vez credenciales con permiso (no se guardan) y luego trabaja con el usuario designado.

## 20. 🔧 Fase 2 · notas técnicas (14/dic/2026)
* **Plataforma:** se cambió a **.NET 10 LTS** (.NET 8 terminó soporte el 10/nov/2026). La app se compilará x86; las bibliotecas son AnyCPU.
* **Corrección a H3:** `fInicioSesionSDK` no regresa código (es `void` en el SDK); quien valida usuario y contraseña es `fSetNombrePAQ`. El orden de la v3 era correcto; lo que faltaba era el manejo del error.
* **H8 (nuevo):** en VB.NET `Long` es de 64 bits. `fAltaDocumento(ByRef Long)` funcionaba de casualidad y `fBuscaDireccionDocumento(ByVal Long)` desbalancea la pila en x86. En la v4 todas las firmas usan `int` de 32 bits.
* **Exportación:** antes de crear, se busca en Comercial por concepto + referencia `PV4-folio`; si un movimiento falla se borra el documento a medias.
* **Pendiente de validar en el servidor real:** `sql\90_Verificar_Comercial.sql` (columnas, costo en `admCostosHistoricos`, saldo de crédito, existencia de los 32 códigos de calibre y corte).

**Tamaño de ventana (14/dic 10:50 AM):** la ventana principal no se puede achicar a menos de **1470 × 1030** (`MinWidth`/`MinHeight` en Avalonia). Los diseños están hechos a 1920 × 1080 y deben acomodarse sin perder controles hasta ese mínimo.

### 20.1 Resultado de `90_Verificar_Comercial.sql` en el servidor real (14/dic 11:01 AM)
* ✔ Todas las columnas que lee el POS existen.
* Largos en bytes: `CREFERENCIA` 20, `CDESTINATARIO` 60, `CCUENTAMENSAJERIA` 120 (pendiente confirmar si son `varchar` o `nvarchar` para saber el máximo en caracteres).
* Costo (`CMETODOCOSTEO` = 2, promedio por almacén): PL5204 = 7,613.23 (11/sep/2025), PL5208 = 16,671.67 (16/ene/2026), PL6210 = 0 (19/mar/2026). Los montos parecen **por hoja**, pero el POS vende placa **por kg** → pendiente aclarar la unidad.
* Saldo de crédito: sin resultado porque `CL0458` era un cliente de ejemplo; falta probar con un cliente real.
* ⚠️ **PL5201 (1/16") y PL5202 (1/8") no existen en Comercial.** Los 30 códigos restantes (placas y servicios SC) sí existen.

## 21. 💲 Costos propios y venta por fracción de pieza (14/dic/2026 11:36 AM)

**Contexto (José Antonio):** por auditorías y errores pasados, el costo de Comercial no es confiable (inventarios negativos desde hace años, p. ej. PL5204 con existencia −4.313). El cliente pidió un catálogo de costos independiente.

**Decisiones:**
* **Precio y costo son por pieza entera** en Comercial (PL5204: precio L1 9,660.29 por hoja; costo prom. 7,613.2313). La placa se vende en **fracción de pieza**: `piezas = kg ÷ kg por pieza` (Importe extra 1 = 467.20), redondeado a **6 decimales** como en la v3 (`agregaMovtoExterno`). Ej.: 297.68 kg → 0.637158 pz × 9,660.29 = $6,155.13.
* **Catálogo de costos `pv_CostosProducto`** (migración 0002): código, nombre, vigente desde, costo por pieza, origen (copia Comercial / Excel / manual), usuario y fecha de captura. Guarda historial: un costo nuevo con fecha posterior no borra el anterior; misma fecha = corrección.
* **Carga inicial:** copiar tal cual los costos actuales de Comercial (costo histórico más reciente del almacén 1).
* **Fecha de inicio** (`Costos.ConsiderarDesde`): mientras no se capture, o antes de esa fecha, el supervisor ve «sin costo» y no hay tope de descuento por costo. Costo 0 = sin costo.
* **Excel:** exportar el catálogo (tabla con renglones alternados), editarlo y volver a importar. Columnas Código, Nombre, Fecha, Costo (acepta sin acentos y en cualquier orden); errores por renglón sin importar nada a medias.
* Solo Administrador puede modificar costos.

**Pendiente:** fecha de inicio de costos; pantalla de catálogo de costos en los diseños; cantidades en piezas en las pantallas de captura y autorización.

**Decisiones (14/dic 11:52 AM):**
* La **fecha de inicio de costos** la captura el Administrador en pantalla (no hay fecha fija).
* **PL5201 y PL5202** (no existen en Comercial) quedan **desactivados** (migración 0003). El Administrador los puede reactivar o cambiar de código desde el catálogo de calibres (`GuardarCalibreAsync`).
* Corregida una carrera al arrancar dos cajas a la vez: la tabla `pv_VersionBase` ahora se crea dentro del candado de migración.

**Captura de cantidad (14/dic 12:55 PM, como la v3):** al capturar el código, el Enter se detiene en **Kg totales** solo si el producto tiene kilos por pieza (Importe extra 1) y en **Metros tot.** solo si tiene metros por pieza (Importe extra 2). Si solo tiene metros, omite kg; si no tiene ninguno, solo pasa por Cantidad. Al cambiar cualquiera de los tres (piezas, kg o metros) se recalculan los otros dos (`ConversionPiezas.CamposCaptura` / `Recalcular`).
