# ZAREK AUTO CLICKER PRO 0.2.0 · Multiacción

Multiacción incorpora tarjetas concurrentes para teclado, botones de ratón y rueda. Cada tarjeta configura entrada, tiempos, posición y repetición. Los atajos globales e individuales son opcionales. Las tarjetas y su orden se guardan localmente y se pueden exportar a JSON. Una importación reemplaza la configuración de Multiacción previa confirmación.

La parada de emergencia sigue siendo Ctrl + Shift + F10. Durante una sesión, las acciones de ratón ceden el turno del cursor y las tarjetas activas conservan su configuración. El máximo desde la interfaz es de 50 tarjetas y 500 pulsaciones objetivo por segundo. Se conservan las preferencias del Autoclicker v0.1.1 y la aplicación vuelve a abrir con los motores detenidos.

Se generaron un ZIP autocontenido para Windows x64 de 72,42 MiB y un ZIP ligero de 2,16 MiB. La edición ligera requiere .NET Desktop Runtime x64 10.0.15 o una revisión posterior de .NET 10. Extrae la edición elegida y abre `Zarek.AutoClicker.Desktop.exe`. [Hashes SHA-256](SHA256SUMS-v0.2.0.txt)

La compilación Release y las 48 pruebas unitarias pasaron en Windows 11 x64. En la sonda nativa, 50 tarjetas de teclado completaron 800 pulsaciones y su ventana recibió las 800 bajadas y 800 subidas. La validación física de hardware y monitores, Windows 10 22H2 y las pruebas prolongadas están pendientes. [Resultados y capturas](VALIDATION.md)

Esta versión se revisa en un PR dependiente de la v0.1.1. [PR #2](https://github.com/zarek-cod/zarek-auto-clicker-pro/pull/2)

ZAREK AUTO CLICKER PRO

Copyright © 2026 ZAREK.

Todos los derechos reservados sobre los componentes originales que correspondan a su titular.
