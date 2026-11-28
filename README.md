# ZAREK AUTO CLICKER PRO

Autoclicker individual para Windows x64. La versión 0.1.0 incluye automatización de ratón y teclado, clic simple y doble, asignación por pulsación física, intervalos y tiempos avanzados, repetición, posición fija, bandeja y preferencias locales. Multiacción y Macros aparecen como próximas funciones.

## Abrir el portable

Descarga el ZIP de la [versión preliminar v0.1.0](https://github.com/zarek-cod/zarek-auto-clicker-pro/releases/tag/v0.1.0), extráelo y ejecuta `Zarek.AutoClicker.Desktop.exe`. Conserva el contenido de la carpeta junto al ejecutable. El paquete incluye .NET Desktop 10.0.15 y se ejecuta sin instalación ni elevación. Si lo compilas localmente, el ZIP se genera en `artifacts/`.

![Autoclicker con el tema ZAREK ELECTRIC](docs/capturas/01-autoclicker.png)

1. Pulsa una cápsula para asignar la acción automática o un atajo. Presiona una tecla o botón físico. Escape cancela y la captura vence a los diez segundos.
2. Ajusta el intervalo y la duración de pulsación. En **Tiempos avanzados** puedes configurar un retraso inicial y un límite de tiempo. El límite comienza después del retraso.
3. Para trabajar con otra ventana, pulsa **Armar**, selecciona la ventana de destino e inicia con el atajo. Los atajos iniciales son F6 y F7. En modo **Mantener**, la sesión dura hasta que sueltes el atajo de inicio.
4. Usa **Detener**, el atajo asignado o **Ctrl + Shift + F10** para la parada de emergencia. La parada de emergencia también desarma la escucha en segundo plano.
5. Para elegir una posición fija, pulsa **Elegir en pantalla** o escribe coordenadas físicas X/Y. El modo fijo mueve el cursor al punto. El bloqueo es opcional y requiere que Windows confirme la parada de emergencia.

El intervalo operativo mínimo es 5 ms y la pulsación mínima es 1 ms. Los microsegundos son una unidad de configuración. La frecuencia medida depende de la planificación y la carga de Windows. **Acciones** cuenta secuencias completas y **Pulsaciones** cuenta pares de bajada y subida enviados, incluidas las liberaciones tras una cancelación. La recepción depende de la aplicación de destino.

Las preferencias se guardan en `%LOCALAPPDATA%\ZAREK\AutoClickerPro\preferences.json`. Puedes restaurarlas o eliminarlas desde **Configuración**. La aplicación funciona localmente, sin cuentas, publicidad ni telemetría. Usa la automatización en destinos donde tengas autorización.

## Compilar y probar

Abre `Zarek.AutoClicker.sln` en Visual Studio 2026 con la carga de trabajo **Desarrollo de escritorio de .NET**. Establece `Zarek.AutoClicker.Desktop` como proyecto de inicio. En Visual Studio Code abre la carpeta raíz, instala C# y C# Dev Kit y selecciona **Depurar ZAREK**. Las tareas **Compilar ZAREK** y **Probar ZAREK** están en `.vscode`.

Ejecuta en PowerShell desde la raíz, con el SDK .NET 10 indicado en `global.json`.

```powershell
dotnet restore Zarek.AutoClicker.sln
dotnet build Zarek.AutoClicker.sln -c Release --no-restore
dotnet test Zarek.AutoClicker.sln -c Release --no-build
& .\distribution\Portable\Publish.ps1 -RuntimeVersion 10.0.15
```

Windows 11 x64 se verificó en la compilación 26300. Windows 10 22H2 x64 sigue siendo un objetivo técnico pendiente de prueba. Microsoft publica una lista de ediciones y versiones de Windows con soporte vigente para .NET. [Compatibilidad oficial de .NET en Windows](https://learn.microsoft.com/dotnet/core/install/windows)

Consulta [Arquitectura](docs/ARCHITECTURE.md), [Diseño](docs/DESIGN-SYSTEM.md), [Validación](docs/VALIDATION.md) y los documentos de `legal/`.
