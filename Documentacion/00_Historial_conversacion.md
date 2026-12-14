# 💬 Historial — Análisis y rediseño del PV Metales Alfa

## 14/dic/2026

- **Usuario:** pidió analizar el código fuente del punto de venta (VB.NET, sincroniza con CONTPAQi Comercial vía SDK y SQL directo), hacer un mejor modelado con documentación y diseños de pantalla, despejar dudas primero y solo después programar en C# con Avalonia UI.
- **Usuario:** "empieza la revisión".
- **Claude:** leyó todo el código (formularios, clases, módulo SDK, PLACA.PRG, XML de configuración, scripts SQL). Entregó:
  - `01_Analisis_PV_Metales_Alfa.md`: arquitectura actual, flujos, modelo de datos, reglas de negocio, 16 hallazgos (3 críticos: doble exportación con F10, porcentajes IVA/descuento mezclados, login que no valida contraseña), propuesta .NET 8 + Avalonia y preguntas.
  - Diseños de pantalla (canvas): POS principal, inicio de sesión, cálculo de placas, historial; temas claro, oscuro y alto contraste; grids con renglones alternados; iconos en menús y etiquetas. https://claude.ai/artifact/CEoxuD6q6EVpa3Aw5PXuEE
- **Usuario:** los resultados y códigos estarán en `C:\proyectos\{nombre proyecto}`.
- **Pendiente:** que el usuario responda las preguntas de la sección 9 del análisis. No se programa hasta entonces.
- **Usuario (2:52 AM):** respondió las dudas A–F (ver sección 11 del análisis). Preguntó qué propongo para la puesta en marcha (A-4), si me puedo conectar a SQL (B-1) y pidió un ejemplo de H7 (N-6).
- **Claude:** registró las decisiones (sección 11), agregó propuestas (sección 12: piloto en 1 caja, algoritmo de partición con simulación, autorización de descuentos y de crédito por supervisor, ejemplo de H7) y las dudas que quedan (sección 13).
- **Usuario (3:33 AM):** aprobó A-4; tope con IVA; solo láminas/placas se parten; costo según el tipo de costo del producto; sí convertir cotización; preguntó si la contraseña cifrada es por equipo. Abrió SSMS para que revisara `pv_documentos`.
- **Claude:** leyó en SSMS (solo lectura) el esquema real de las 4 tablas `pv_*` y datos de muestra. Confirmó H2 con datos (IVA guardado = 0.16% del subtotal; descuento guardado como 10). Agregó secciones 14 y 15 al análisis y la propuesta de configuración por caja + compartida.
- **Usuario (3:48 AM):** los productos que se parten son los de `Calibres.xml`.
- **Claude:** lo registró (15.3); señaló que el XML solo tiene placas, dos códigos sospechosos y que en el código no hay pantalla para editar calibres.
- **Usuario (3:55 AM):** códigos en mayúsculas; migrar los XML a la base; pidió catálogo de tipos de corte y calibres asignables a productos con fórmula de corte.
- **Claude:** propuso el modelo Material / Calibre / Tipo de corte / Producto de corte (sección 16).
- **Usuario (3:59 AM):** densidad editable (12.5, 12.46 u otro). **Claude:** factor por material editable, 12.5 por omisión.
- **Usuario (4:04 AM):** aprobó cfg por máquina + resto en BD; flujo cajero → supervisor → cajero; supervisor también vende y factura; cajeros sin configuración ni descuentos; preguntó por un rol admin. **Claude:** sección 17 con 3 roles (Cajero, Supervisor, Administrador) y el flujo de estados.

### 14/12/2026 4:10 AM · Diseños v4
- **Claude:** publicó los diseños a 1920×1080: POS principal con flujo de estados y rol Cajero, bandeja de autorización del supervisor (descuento máx. por costo, crédito vía SDK), simulación de remisiones ($2,000 con IVA, malla sugerida para partir) y catálogos de corte (Materiales, Calibres, Tipos de corte, Productos de corte). Historial también a 1920×1080. Nuevas teclas: Ctrl+F11 enviar a revisión, Ctrl+F10 partir remisiones, Ctrl+F2 bandeja.

### 14/12/2026 4:29–4:46 AM · Login y envío
- **José Antonio:** login solo usuario/contraseña/caja; agente asignado; SUPERVISOR siempre existe con rol admin. **Claude:** login rediseñado.
- **José Antonio:** ¿cómo se manejan los domicilios de entrega? Explicó la pestaña Envío de Comercial: destinatario = quien recibe; cuenta mensajería = referencia (campo más grande); peso = peso de productos; teléfono = del pedido; el pin abre Google Maps y el cliente lo quiere también. **Claude:** todo por SDK (hoy hay UPDATE directo), botón «Ver en mapa», campo de ubicación y QR (sección 18).
- **José Antonio (4:54):** mensajería vs referencia, ¿SDK topa a 20? **Claude:** ambos 60; el 20 es la referencia del documento.
- **José Antonio (4:56):** casilla desmarcada (talleres → obra). **Claude:** diseñó la ventana de envío.
- **José Antonio (5:01):** ¿filtrar al capturar y evitar altas repetidas? **Claude:** filtro en vivo + aviso de coincidencia; catálogo por cliente en BD POS; en Comercial la copia por documento es normal.

### 14/12/2026 5:06 AM · Fase 1 aprobada
- **José Antonio:** aprobó diseños y fase 1 (preguntó qué es «dominio»: reglas de negocio puras, probables sin Comercial).
- **Claude:** creó la solución .NET 8 (Dominio, Datos, Comercial x86, Pruebas), 47 pruebas en verde y `sql/01_Crear_PV_MetalesAlfa.sql` (sin ejecutar). Fórmulas de placa y corte copiadas de frmCalculoPiezas (kg a 2 decimales, corte (L1+L2)×pz o D×3.1416×pz si alguna medida > 0.20 m).
- **José Antonio (5:18–5:26):** ¿la BD la crea el programa? Sí; en la config se pone el usuario SQL designado por sistemas. **Claude:** creación/actualización automática con pv_VersionBase y credenciales elevadas solo si faltan permisos (secc. 19).

### 14/12/2026 5:28 AM · Fase 2
- **José Antonio:** el 5/8" es PL6210.
- **Claude:** fase 2 terminada: .NET 10 LTS, configuración por caja con DPAPI, migrador automático con candado para 4 cajas, repositorios, consultas a Comercial (solo lectura), SDK en hilo dedicado y exportador sin duplicados. 61 pruebas (14 contra SQL Server 2022 real en contenedor). Corrige H3 y documenta H8.
- **José Antonio (10:50):** mínimo de pantalla 1470×1030; va a revisar sql/90_Verificar_Comercial.sql.
- **José Antonio (11:02):** mandó resultados del script 90. **Claude:** columnas OK; dudas: unidad del costo (¿por hoja vs kg?), PL5201/PL5202 inexistentes, tipo de CDESTINATARIO.

**José Antonio (11:36 AM):** costos de Comercial no son confiables (auditorías, inventarios negativos); catálogo propio editable a mano o por Excel con código, nombre, fecha y costo; copiar los costos actuales y pedir una fecha de inicio; costos y precios por pieza entera, se vende fracción de pieza por kilos.
**Claude:** cantidad en piezas = kg ÷ kg por pieza (6 dec.); tabla pv_CostosProducto con historial, copia inicial desde Comercial, Excel ida y vuelta, fecha de inicio Costos.ConsiderarDesde; 67 pruebas OK (sección 21).

**José Antonio (11:52 AM):** fecha de costos la pone el Administrador; desactivar PL5201/PL5202 pero que el Admin los pueda capturar después; ¿conviene GitHub?
**Claude:** migración 0003 desactiva los dos; GuardarCalibreAsync para el Admin; arreglada carrera en pv_VersionBase; 67 pruebas OK x3; recomienda repo privado en GitHub.

**José Antonio (12:55 PM):** si el producto tiene factor de kilos se puede capturar kg; si tiene metros, también; solo metros omite kg; sin nada no se detiene.
**Claude:** CamposCaptura/Recalcular en el dominio (piezas↔kg↔metros), 2 pruebas nuevas.
