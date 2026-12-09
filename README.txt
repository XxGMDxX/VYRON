VYRON 1.0.2 - Public Edition

For the current build and GitHub publication instructions, see README.md.

GPUControlLab v3.10.1-E1 Beta - OEM / EC Lab

NUEVO EN E1
-----------
- Consolida Fintek Fan Center F3 + Hardware Sandbox/Aura.
- Agrega OEM / EC Lab read-only para HP, Dell y Acer.
- Agrega ACPI EC RAW 00-FF + baseline/diff + export JSON.
- Agrega provider Sandbox `acpi-ec` para futuras recetas model-specific sin recompilar.
- Mantiene las rutas estables de Fan Center; ver OEM_EC_E1.txt.

GPUControlLab v3.10.1 Beta - Zero Setup / Remote Lab

GPUControlLab v3.9.0 Beta - Super I/O / EC Discovery + Motherboard / PCIe + AMD ADLX/ADL
=====================

Mini-suite de diagnóstico GPU estilo GPU-Z, orientada a reparación.

PESTAÑAS
--------
Graphics Card
- Nombre GPU
- Driver
- VBIOS version (NVIDIA/NVML)
- No flashea ni escribe ROM

Sensors
- Temperatura
- Core clock
- Memory clock
- GPU load
- Power / power limit
- VRAM
- Fan (RPM vía NVAPI si existe)

Fans
- NVIDIA NVML oficial
- NVIDIA NVAPI ClientFanCoolers privada
- AMD ADL legacy cuando el driver ofrece escritura + restore seguro
- ADLX moderno: lectura/capability discovery en v3.7.0; escritura diferida
- Manual 0-100
- Auto/default
- Comparación de backends disponibles

Clocks
- Core VF offset
- Memory VF offset
- Consulta de límites
- Reset

OpenCL Stress
- Sin ventana/render
- Kernel de ALU + memoria
- Duración configurable
- Buffer configurable
- Kernel rounds
- Abort automático por temperatura: NVML -> AMD ADLX -> AMD ADL fallback

Diagnostics
- Snapshot
- NVAPI RAW/HEX
- NVML capabilities
- Log
- API Console

API CONSOLE
-----------
Escribe:
  help

Ejemplos:
  gpu
  sensors
  vbios
  nvml caps
  nvapi raw
  nvapi tach
  fan status
  fan nvml set 50
  fan nvml auto
  fan nvapi set 50
  fan nvapi auto
  clock status
  clock core 100
  clock mem 500
  clock reset
  stress list
  stress start 60
  stress stop
  diag snapshot

SEGURIDAD DE CONSOLA
--------------------
No se permiten IDs arbitrarios de NVAPI ni llamadas con buffers crudos.
Las APIs privadas esperan layouts exactos y una llamada arbitraria mal
formada puede resetear/colgar el driver.

OPENCL
------
Usa OpenCL.dll del runtime del driver.
El stress es vendor-neutral: NVIDIA/AMD/Intel si exponen OpenCL GPU.

AMD
---
Ruta moderna: AMD ADLX para enumeracion, identidad, telemetria y discovery de tuning.
Fallback legacy: AMD ADL/Overdrive para hardware compatible y control de fan seguro.
OpenCL continua siendo vendor-neutral para stress/compute.

VBIOS
-----
NVIDIA VBIOS version se obtiene con nvmlDeviceGetVbiosVersion.
El volcado físico .rom y parser ROM quedan para la siguiente revisión,
separados de las operaciones de escritura/flasheo.

COMPILAR
--------
1. Ejecuta BUILD.bat
2. Abre:
   bin\Release\net10.0-windows\GPUControlLab.exe

Requiere .NET 10 SDK para compilar.

NOTA
----
Cierra Fan Control / MSI Afterburner / NVIDIA App al hacer pruebas de
fan o clock para evitar dos programas escribiendo al mismo tiempo.


MOTHERBOARD / PawnIO
--------------------
Backend:
  LibreHardwareMonitorLib 0.9.6 -> PawnIO -> Super I/O / EC

Incluye:
- detección de controles PWM escribibles
- lectura de fan RPM de motherboard
- temperaturas expuestas por LibreHardwareMonitor
- manual 0-100%
- restaurar Default/BIOS
- todos los canales a AUTO

API Console:
  mb list
  mb status
  mb set 0 50
  mb auto 0
  mb auto-all

REQUISITOS
----------
- PawnIO instalado por separado
- ejecutar GPUControlLab como administrador

GPUControlLab no usa WinRing0.


FAN CENTER v3.2
---------------
La pestaña Fans ahora reúne todos los endpoints detectados:

- NVIDIA NVML
- NVIDIA NVAPI ClientFanCoolers
- Motherboard/PawnIO

Cada fan/header aparece como una tarjeta con:
- nombre/backend
- RPM
- porcentaje reportado
- Auto
- Manual
- Curva
- slider individual
- editor de curva

CURVA HÍBRIDA
--------------
La fuente actual de curva es GPU Temperature por NVML.

Esto permite:
  GPU temperatura -> PawnIO motherboard header -> ventiladores GPU

Curva por defecto:
  30C 25%
  40C 30%
  50C 40%
  60C 55%
  70C 70%
  80C 90%
  85C 100%

La curva interpola linealmente entre puntos.
Los puntos pueden arrastrarse con el mouse y se pueden agregar puntos
haciendo clic en un espacio vacío del gráfico.

FAILSAFE
--------
Si se pierde la temperatura NVML mientras un fan está en Curve,
puede enviarse 100% automáticamente.

CONSOLA
-------
  fans list
  fans set 0 60
  fans curve 0
  fans auto-all


FAN CENTER v3.3 - UI
--------------------
Correcciones:
- Las tarjetas ya NO se destruyen y recrean cada segundo.
- La telemetría solo actualiza Label/TrackBar/estado existente.
- Se elimina el parpadeo y el salto de scroll/layout al actualizar PWM/RPM.
- El contenedor usa DoubleBufferedFlowLayoutPanel.
- Layout de ventiladores:
    izquierda -> derecha
    salto automático a la siguiente fila al llenarse el ancho.
- Tarjetas más compactas para mostrar varias en la misma fila.

La redetección sí reconstruye las tarjetas, porque puede cambiar la lista
de hardware detectado. La actualización normal de sensores no.


FAN CENTER v3.4 - TELEMETRIA CPU/GPU
-----------------------------------
- Nueva barra vertical de telemetria en vivo dentro de Fan Center.
- Muestra CPU y todas las GPUs detectadas por LibreHardwareMonitor.
- Cada dispositivo muestra:
    temperatura actual
    frecuencia actual en MHz o GHz
- CPU: usa temperatura de package/core cuando esta disponible y promedio
  de clocks de nucleo para representar la frecuencia actual.
- GPU: prioriza GPU Core temperature y GPU Core clock.
- La barra solo actualiza labels durante el refresco normal para conservar
  la correccion anti-parpadeo de v3.3. Solo se reconstruye si cambia la
  lista de dispositivos o al pulsar Redetectar.
- LibreHardwareMonitorLib actualizado a 0.9.6 estable, que amplia la
  telemetria Intel/IGCL respecto de 0.9.5.


GPUControlLab v3.5 - MODULAR CORE / CAPABILITY DETECTION
-------------------------------------------------------
- Nueva pestana Hardware / Capabilities.
- Inventario logico de CPU, GPU y motherboard.
- Cada backend aporta capacidades mediante IHardwareCapabilityProvider.
- Se combinan capacidades de LibreHardwareMonitor, NVML, NVAPI, OpenCL y PawnIO.
- La deteccion de soporte de escritura NO escribe al hardware.
- Nueva estrategia IFanEndpointDriver:
    NVML
    NVAPI
    Motherboard/PawnIO
  MainForm deja de decidir con switches como refrescar/escribir cada fan.
- Preparado para agregar ADLX, ADL, IGCL, Super I/O y EC como modulos.

Nuevos comandos de consola:
  caps list
  caps refresh

Ver ARCHITECTURE_v3_5.txt para la estructura y el roadmap tecnico.


GPUControlLab v3.5.2 - CAPABILITY VIEWER / SPLITTER FIX
============================================
- The Hardware / Capabilities tab now loads the first device details explicitly.
- Added a visible header for the selected device capability list.
- The details pane keeps a usable minimum height when the window is resized.
- Selection now falls back to the focused ListView item when needed.
- The summary line shows the selected device capability count.
- Source project only; no compiled binaries are included.


GPUControlLab v3.5.2 - STARTUP FIX
----------------------------------
- Corrige InvalidOperationException al construir Hardware / Capabilities.
- SplitterDistance ya no se fija antes de que WinForms conozca el tamaño real del SplitContainer.
- La división de inventario/detalles se inicializa de forma segura después del layout.
- Mantiene la carga automática del primer dispositivo y la lista detallada de capacidades.
- Entrega solo código fuente; sin bin/obj ni ejecutables compilados.


GPUControlLab v3.6.0 - AMD ADL PHASE 1
=====================================
Primera integracion AMD nativa dentro del Modular Core.

AMD ADL
-------
- Carga dinamica del runtime ADL instalado por el driver AMD:
    x64: atiadlxx.dll
    x86: atiadlxy.dll
- No se distribuyen DLL de AMD dentro del proyecto.
- Enumeracion de adaptadores Radeon fisicos.
- Deteccion read-only de Overdrive y capacidades; no se realizan escrituras de prueba.
- Telemetria ADL OD5 cuando el driver/producto la expone:
    temperatura
    core clock
    memory clock
    GPU utilization
    fan PWM read
    fan RPM read
- Fan Center agrega endpoint AMD ADL solo cuando el driver anuncia:
    PWM percent write
    restore-to-default
  Esto evita dejar una GPU en manual si no existe una ruta segura de regreso a AUTO.
- Manual y Curve reutilizan IFanEndpointDriver.
- Al cerrar GPUControlLab, cualquier endpoint AMD ADL modificado intenta volver a Default.
- CurrentTemperature usa AMD ADL como fallback en sistemas AMD-only, por lo que el limite
  termico del stress OpenCL y las curvas pueden recibir temperatura aun sin NVML.

AMD ADLX
--------
- Se detecta de forma read-only el runtime moderno amdadlx64.dll/amdadlx32.dll y su version.
- En esta fase NO se reclaman capacidades ADLX ni se llama tuning mediante ADLX.
- La siguiente fase AMD implementara el binding ADLX moderno para Radeon que ya no usa
  los controles de ventilador legacy de Overdrive 5.

CAPABILITIES
------------
Hardware / Capabilities puede mostrar AMD ADL como backend real y marca solamente las
funciones que el adaptador/driver confirma mediante consultas de lectura/capability flags.

Nuevos comandos:
  amd status
  adlx status

Version fuente: v3.6.0 Beta. No incluye bin/obj ni ejecutables compilados.


GPUControlLab v3.7.0 - AMD ADLX MODERN SUPPORT
==============================================
Segunda fase AMD sobre la base estable v3.6.0.

AMD ADLX
--------
- Binding C# directo al runtime instalado por Radeon Software:
    x64: amdadlx64.dll
    x86: amdadlx32.dll
- No se distribuyen DLL ni binarios de AMD.
- Binding alineado con el ABI publico del SDK ADLX 1.5.0.124.
- Inicializacion preferida mediante ADLXInitializeWithCallerAdl cuando el contexto ADL2 ya existe;
  fallback a ADLXInitialize y a la ruta oficial para driver incompatible/legacy cuando corresponde.
- Si el runtime instalado es anterior, GPULAB solicita una version compatible y descubre
  funciones por GPU en lugar de asumir que todas existen.
- Enumeracion moderna de GPUs Radeon.
- Identidad ADLX:
    nombre
    vendor/device/revision/subsystem IDs
    PNP string
    VRAM total/tipo
    BIOS info cuando el driver la expone
- Performance Monitoring con support discovery antes de leer:
    GPU temperature
    hotspot temperature
    core clock
    VRAM clock
    GPU utilization
    GPU power / total board power
    fan RPM
    VRAM metric
    voltage
    intake temperature
- Hardware / Capabilities incorpora AMD ADLX como provider independiente.
- Nuevas capabilities de discovery para hotspot, voltage, intake temperature y
  soporte de tuning manual GFX/VRAM/Fan/Power.
- Sensors puede usar ADLX directamente en un sistema AMD-only cuando NVML no existe.
- CurrentTemperature prioriza ADLX y luego cae a ADL para el limite termico del
  OpenCL Stress y las curvas software.
- Diagnostics / `adlx status` muestra GPUs, metricas soportadas, tuning discovery
  y snapshot de metricas actuales.

CONTROL DE FAN ADLX
-------------------
ADLX informa si Manual Fan Tuning existe, pero v3.7.0 NO realiza escrituras ADLX.
La API moderna trabaja con estados/puntos de curva y una restauracion segura requiere
capturar y preservar la curva anterior. Hasta implementar esa transaccion completa,
Fan Center sigue usando AMD ADL como backend de escritura cuando ADL ofrece tanto
manual PWM como restore-to-default. No se hacen escrituras de prueba.

ORDEN AMD
---------
Telemetria/capabilities: ADLX -> ADL fallback
Fan write: ADL seguro por ahora
OpenCL: independiente del vendor

Version fuente: v3.7.0 Beta. Sin bin/obj, EXE, DLL ni PDB compilados.


GPUControlLab v3.8.1 - MOTHERBOARD / PCI EXPRESS PLATFORM
---------------------------------------------------------
- Nueva pestana visible "Motherboard / PCIe".
- Resumen de placa base, BIOS/UEFI, modo de firmware y controladores de chipset.
- Arbol de hardware/Super I/O reportado por LibreHardwareMonitor/PawnIO.
- Lectura de temperaturas, voltajes, RPM y PWM/control disponibles.
- Inventario PCI/PCIe nativo mediante Windows SetupAPI.
- Lee Current/Maximum PCIe link speed y link width sin escribir configuracion PCI.
- Presenta generacion, lanes y GT/s (ej. PCIe 4.0 x16 · 16.0 GT/s).
- Nuevo Board Diagnostic Report exportable a TXT.
- Hardware / Capabilities agrega motherboard identity, BIOS info, chipset,
  Super I/O, PCIe topology y PCIe link capabilities.
- Comandos nuevos:
    board status
    pcie status

La identificacion de board/BIOS/PCIe funciona aunque PawnIO no este disponible.
Sensores y control de headers dependen del Super I/O/EC que LibreHardwareMonitor
pueda exponer mediante PawnIO.


GPUControlLab v3.8.1 - PCIe LIVE
- PCIe Current Link polls every 1 second without rebuilding ListView rows.
- Compact PCIe view hides bridges/root ports/generic system entries by default.
- "Mostrar internos" reveals the complete raw inventory.
- NVIDIA current/max PCIe generation + width can be refined through NVML when supported.


GPUControlLab v3.9.0 - SUPER I/O / EC DISCOVERY LAYER
=====================================================

Nueva pestaña: Motherboard / PCIe -> Super I/O / EC.

Objetivo de esta fase:
- Detectar y catalogar Super I/O y Embedded Controllers sin escribir registros.
- Mostrar fabricante/familia, identificador LHM, Device ID cuando el sondeo LPC lo expone,
  puerto de configuracion y base HWM cuando aparecen en el reporte diagnostico.
- Enumerar temperaturas, tacometros, controles/PWM, voltajes y otros sensores por nodo.
- Conservar probes parciales/desconocidos para poder agregar soporte con reportes de placas reales.

Familias catalogadas inicialmente:
- Nuvoton NCT55xx/NCT61xx/NCT66xx/NCT67xx
- ITE IT86xx/IT87xx
- Fintek F718xx
- Winbond W836xx
- ASUS ATK0110
- IPMI/BMC cuando LHM lo expone
- Embedded Controller (EC) expuesto por LHM

Seguridad:
La capa SuperIoProbeBackend es READ-ONLY. No escribe registros LPC/Super I/O ni cambia PWM.
Los controles de ventilador que ya existian continúan pasando por el backend validado de LHM/PawnIO.
La escritura nativa por familia se habilitara solo despues de validar lectura/identidad en hardware real.

Comandos de consola:
  superio status
  superio raw

Reportes:
  Exportar probe -> GPULAB_SuperIOProbe_*.txt
  Exportar reporte de motherboard ahora incluye Super I/O/EC y extracto LPC diagnostico.


VYRON 1.0.2 PUBLIC GITHUB BUILD
===================
This public tree excludes LabLink/remote telemetry and does not contain private endpoints, IPs or shared secrets.


ZERO SETUP (VYRON 1.0.2)
--------------------
For distribution use PUBLISH_EXE.bat. The result is self-contained and does not require .NET on the end-user PC.
At startup VYRON silently ensures PawnIO 2.2.0 is installed for motherboard/Super I/O access.
See DEPENDENCIES_v3_10_1.txt.
