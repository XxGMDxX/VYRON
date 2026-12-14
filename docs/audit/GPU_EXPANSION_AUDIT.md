# VYRON — Auditoría de expansión GPU AMD e Intel

## Estado de esta fase

Estado consolidado: la enumeración DXGI, el probe Level Zero, la telemetría IGCL y el endpoint Intel de ventilador están implementados de forma opcional y condicionada por capacidades reales. Las operaciones de escritura siguen bloqueadas cuando no existe lectura válida y restauración automática verificable.

Esta fase deja implementadas la primera capa de descubrimiento universal de GPU para Windows y una primera integración IGCL de solo lectura. Es una ampliación incremental; no declara todavía compatibilidad completa con Level Zero ni nuevas operaciones de escritura.

## Evidencia inicial

- El proyecto ya contenía bindings dinámicos de AMD ADLX y ADL con selección por exportaciones y sondeo de capacidades.
- Intel no tenía un binding IGCL propio: la detección dependía del árbol de sensores de LibreHardwareMonitor.
- NVIDIA conserva NVAPI/NVML.
- `PciExpressBackend` ya realiza inventario PCIe, pero no era la identidad común de todos los proveedores GPU.
- En el equipo de validación, WMI devolvió dos adaptadores reales: Intel UHD Graphics 630 y NVIDIA GeForce GTX 780, ambos `Status=OK`, con PNP/PCI y controladores visibles.

## Cambios implementados

### Descubrimiento Windows/PNP

`WindowsGpuDiscovery` consulta una sola vez `Win32_VideoController` durante la reconstrucción de capacidades y obtiene, cuando está disponible:

- nombre del adaptador;
- PNPDeviceID;
- PCI vendor/device/subsystem IDs;
- versión del controlador;
- procesador de vídeo reportado por Windows;
- memoria del adaptador reportada por Windows;
- estado del dispositivo.

La clave preferida usa el `PNPDeviceID`, no la posición de la GPU en una lista. El parser reconoce vendor IDs genéricos para NVIDIA (`10DE`), AMD (`1002`) e Intel (`8086`) y conserva `Unknown` para dispositivos no identificados.

### Integración con capacidades

`WindowsGpuCapabilityProvider` publica únicamente identidad, memoria cuando Windows la informa y presencia PCI/PNP. No publica temperatura, potencia, reloj ni ventilador a partir de WMI.

El `HardwareInventory` intenta fusionar la identidad Windows con un único proveedor nativo del mismo fabricante/nombre. Si hay varias GPU indistinguibles, evita fusionarlas automáticamente y deja la ambigüedad visible.

### DXGI 1.1

`WindowsGpuDiscovery` incorpora una enumeración opcional mediante `CreateDXGIFactory1`/`EnumAdapters1`. La capa conserva LUID, memoria dedicada, memoria compartida, flags de adaptador software y los identificadores PCI publicados por DXGI. La correlación con WMI se realiza solo cuando fabricante y nombre normalizado producen exactamente un candidato; en caso ambiguo se mantienen identidades separadas. DXGI no se utiliza para inventar sensores ni habilitar escrituras.

### Intel Level Zero / Sysman

`IntelLevelZeroNative` carga opcionalmente `ze_loader.dll`, resuelve `zesInit`, `zesDriverGet` y `zesDeviceGet`, y registra únicamente el número de drivers/dispositivos disponibles. Esta capa es diagnóstica y read-only; no se usan handles de Sysman para escribir tuning, potencia o ventiladores. IGCL sigue siendo el proveedor de métricas y control porque sus estructuras y capacidades están explícitamente verificadas en Vyron.

`DxCoreNative` comprueba de forma segura la disponibilidad de `DXCoreCreateAdapterFactory` y libera el factory COM. La enumeración de adaptadores permanece en DXGI 1.1: la llamada experimental a `CreateAdapterList` fue retirada después de provocar corrupción ABI en el runner lab, por lo que no se presenta como soporte DXCore de enumeración.

## AMD

ADLX sigue siendo el proveedor moderno prioritario y ADL el fallback legacy. La revisión de la documentación oficial confirma que los MCP de ADLX (`amd-perfmonitoring-mcp-server` y `amd-gputunings-mcp-server`) son servidores externos de investigación/validación, requieren Windows x64, Python 3.13, `uv` y un runtime AMD compatible, y no deben convertirse en dependencias de Vyron.

En esta sesión no había un MCP AMD ADLX callable instalado. Por seguridad, no se instalaron servidores externos ni se ejecutaron operaciones de tuning.

## Intel

La documentación oficial de IGCL confirma que `ControlLib.dll` se distribuye con el driver Intel y que las APIs de telemetría son de 64 bits. Las firmas verificadas de `ctlInit`, `ctlClose`, `ctlEnumerateDevices`, `ctlGetDeviceProperties` y `ctlPowerTelemetryGet` se usaron para la implementación nativa de enumeración.

`IntelIgclNative` carga opcionalmente `ControlLib.dll` desde `System32`, exige un proceso x64 y resuelve dinámicamente `ctlInit`, `ctlClose`, `ctlEnumerateDevices` y `ctlGetDeviceProperties`. El proveedor publica identidad, PCI/BDF e indicador de integrada, pero no anuncia sensores todavía. Esto evita presentar como telemetría una estructura aún no validada en todos los drivers.

La capa Windows/PNP y LibreHardwareMonitor siguen funcionando como fallback honesto. En la máquina de validación `ctlInit` acepta la negociación IGCL 1.0, pero `ctlEnumerateDevices` devuelve cero adaptadores; por eso no se habilitan métricas IGCL. Windows sí informa la Intel UHD 630 por WMI. Esta discrepancia queda registrada como limitación del runtime/driver, no como compatibilidad verificada.

## Seguridad

La descripción inicial de Intel como “solo identidad” es histórica; queda superseded por la sección de actualización IGCL al final de este documento, que registra telemetría y control de ventilador con guardas.

La frase histórica de esta sección se interpreta junto con la implementación actual: no hay escrituras exploratorias. IGCL solo escribe mediante `ctlFanSetFixedSpeedMode` después de validar control porcentual, lectura y `ctlFanSetDefaultMode`; el cierre restaura el modo automático.

- Todas las consultas añadidas son de lectura.
- No se realizan escrituras ADL/ADLX/IGCL.
- No se habilita control de ventiladores por mera identificación.
- WMI no se usa como fuente de valores térmicos o energéticos.
- Los runtimes de fabricante siguen siendo opcionales y se cargan desde el sistema.

## Validación

- Build pública actual: 0 errores, 0 advertencias.
- Tests públicos actuales: 54/54; incluyen estabilidad DXGI/WMI, deltas IGCL y probes read-only IGCL/Level Zero/DXCore.
- Build del proyecto raíz/lab: 0 errores, 0 advertencias; las capas IGCL/Level Zero/DXCore quedaron sincronizadas.
- Validación del host: `Win32_VideoController` devolvió Intel UHD Graphics 630 y NVIDIA GeForce GTX 780 con PNP/PCI, versión de driver y estado OK.

## Referencias técnicas

- [AMD ADLX SDK](https://github.com/GPUOpen-LibrariesAndSDKs/ADLX)
- [AMD ADLX MCPs](https://github.com/GPUOpen-LibrariesAndSDKs/ADLX/tree/main/MCPs)
- [AMD ADL API list](https://github.com/GPUOpen-LibrariesAndSDKs/display-library/blob/master/Public-Documents/API%20List.md)
- [Intel Graphics Control Library](https://github.com/intel/drivers.gpu.control-library)
- [Header oficial IGCL](https://raw.githubusercontent.com/intel/drivers.gpu.control-library/master/include/igcl_api.h)

## Actualización de esta fase: IGCL telemetría y ventiladores Intel

Se amplió `IntelIgclNative` con binding dinámico opcional para `ctlPowerTelemetryGet`, `ctlEnumFans`, `ctlFanGetProperties`, `ctlFanGetState`, `ctlFanSetFixedSpeedMode` y `ctlFanSetDefaultMode`. Las unidades y tipos se validan antes de exponer temperatura, voltaje, relojes y temperatura de memoria.

Los contadores de energía y actividad se conservan como contadores acumulativos; no se muestran como vatios ni porcentajes instantáneos sin calcular diferencias entre muestras. El control Intel solo se registra en Fan Center cuando el driver anuncia control fijo, unidades porcentuales, lectura válida y una ruta de restauración automática. El porcentaje se limita a 0–100.

En el host de validación `ControlLib.dll` está presente e IGCL 1.0 inicializa, pero la enumeración devuelve cero adaptadores. No se ejecutó ninguna escritura física y no se declara control de ventilador Intel probado en hardware real. La Intel UHD 630 continúa visible mediante Windows/PNP y los fallbacks existentes.

## Pendiente para la siguiente fase

Los puntos 1 y 4 ya tienen una implementación parcial validada: payload/deltas IGCL y probe de fábrica DXCore. Permanecen pendientes la cobertura multi-GPU simulada más amplia y las pruebas físicas AMD/Intel.

1. Añadir payloads IGCL de temperatura, frecuencia, energía y actividad con validación por versión/`Size`/`Version`.
2. Correlacionar IGCL/ADLX/NVML con PNP, PCI y LUID cuando el backend lo exponga.
3. Añadir snapshots simulados para IGCL, Level Zero y multi-GPU.
4. Evaluar DXCore para completar la cobertura de adaptadores virtuales y rutas WDDM modernas.
5. Ejecutar pruebas reales por fabricante; la máquina actual no valida AMD ni Intel Arc.
