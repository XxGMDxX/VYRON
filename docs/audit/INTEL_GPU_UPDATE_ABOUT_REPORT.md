# Informe: Intel integrada, actualizador y sección Acerca de

Fecha del análisis: 2026-12-13

## Evidencia del diagnóstico

Archivo analizado: `C:\Users\XIV\Documents\VYRON-hardware-20261213-205132.json`

La captura identifica correctamente la GPU integrada:

- `Intel(R) UHD Graphics 630`
- Identidad estable basada en PNP/PCI.
- Utilización D3D disponible: `0 %`.
- Memoria compartida D3D disponible.
- Potencia reportada: `0 W`, proveniente de LibreHardwareMonitor.
- Temperatura, frecuencia, memoria de GPU y ventilador: `null`.
- Estado de temperatura: `Sensor not exposed by the backend`.

Esto demuestra que la identidad y parte de la telemetría llegan a Vyron. La temperatura no se pierde en la interfaz: el proveedor no la expone para esa UHD 630. En el equipo validado, IGCL tampoco enumeró un adaptador Intel usable; por tanto no es seguro convertir el valor ausente en una temperatura inventada ni habilitar control de ventilador.

## Cambios realizados

### Actualizador

`UpdateService` ahora conserva de GitHub Releases:

- Nombre de la release.
- Cuerpo de notas/changelog.
- Fecha de publicación.
- Versión y digest SHA-256 existentes.

Antes de descargar, Vyron muestra las notas de cambios y solicita confirmación. El flujo existente de descarga, validación SHA-256, extracción del actualizador temporal y reinicio se conserva.

### Acerca de

Se añadió una pestaña `Acerca de` que muestra:

- Versión instalada y versión de archivo.
- Producto.
- Runtime de .NET.
- Sistema operativo.
- Arquitectura del proceso y del sistema.
- Directorio de instalación.
- Fuente de actualizaciones.
- Política de sensores reales y control seguro de ventiladores.

### Versionado

Se corrigieron la versión informativa del proyecto y la versión usada por Inno Setup para evitar que el ejecutable o el instalador vuelvan a identificarse como 1.0.9.

## Estado del actualizador

La actualización `v1.0.10` se probó en GitHub Actions con compilación exitosa y publicación del artefacto `VYRON-win-x64.zip`. La release contiene digest SHA-256 y el paquete usado por `UpdateService`.

## Limitación Intel

La UHD 630 de esta captura es reconocida, pero su driver/backend no expone temperatura GPU verificable. La solución correcta es mostrar `N/D` y el motivo, no reutilizar la temperatura de CPU ni asignar un valor predeterminado. Para obtener la temperatura será necesario validar un driver/API que exponga ese sensor en ese hardware concreto; IGCL y LibreHardwareMonitor son opcionales y pueden no ofrecerlo en generaciones antiguas o configuraciones concretas.

No se realizaron escrituras exploratorias ni cambios físicos de ventilador.
