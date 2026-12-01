# ZAREK AUTO CLICKER PRO

Automatización local de teclado y ratón para Windows x64, desarrollada en C# y WPF. La v0.2.2 mejora el manejo del cursor, el selector de coordenadas y la comprobación de atajos. Configuración incluye un diagnóstico técnico copiable.

![Posición fija y clic sin límite en Multiacción](docs/capturas-v0.2.2/02-posicion-fija-sin-limite.png)

## Ediciones portables

Compila o empaqueta la rama de revisión para obtener la v0.2.2. Sigue disponible la [versión preliminar publicada v0.1.0](https://github.com/zarek-cod/zarek-auto-clicker-pro/releases/tag/v0.1.0).

| Edición | Requisitos | Carpeta generada |
|---|---|---|
| Autocontenida | Windows x64 y el runtime incluido .NET Desktop 10.0.15 | `artifacts/v0.2.2/portable-autocontenido/` |
| Ligera | Windows x64 y .NET Desktop Runtime x64 10.0.15 o una revisión posterior de .NET 10 | `artifacts/v0.2.2/portable-ligero/` |

Extrae el ZIP completo y abre `Zarek.AutoClicker.Desktop.exe`. Ambas ediciones usan las mismas preferencias locales y conservan las funciones. [Descargas oficiales de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0)

## Uso

1. Pulsa una cápsula y usa el teclado, un botón del ratón o la rueda vertical. Escape cancela y la captura vence a los diez segundos. La rueda da un paso por acción y carece de modo mantener pulsado como atajo de inicio.
2. Ajusta el intervalo en horas, minutos, segundos, milisegundos y microsegundos. El mínimo es 5 ms para el intervalo y 1 ms para una pulsación. En **Tiempos avanzados** puedes indicar un retraso y un límite.
3. Para usar los atajos en otra ventana, pulsa **Armar** o activa **Escuchar atajos mientras la aplicación esté abierta** en Configuración. F6 y F7 son las asignaciones iniciales.
4. Detén la sesión con el botón, el atajo asignado o **Ctrl + Shift + F10**. La emergencia pausa la escucha en segundo plano hasta que la reactives.
5. Si eliges **Posición fija**, usa la mira con un clic o Intro, o escribe coordenadas físicas X/Y. Puedes cambiar el atajo de la mira en Configuración. El bloqueo requiere que Windows confirme la reserva de emergencia y que el supervisor independiente esté disponible.

En **Multiacción**, agrega una tarjeta por entrada. Si asignas un botón, la tarjeta muestra los modos simple y doble y las opciones de posición. La rueda ofrece las opciones de posición. Las opciones avanzadas conservan el retraso, el límite, la repetición y los atajos. **Iniciar todas** ejecuta las acciones habilitadas. Las de tipo **Mantener** se inician con su propio atajo. Puedes detener una tarjeta y dejar que las demás continúen.

Al iniciar con **Seguir el cursor**, lleva el puntero a la ventana de destino. Si el puntero o el punto fijo están sobre ZAREK, la tarjeta muestra **Esperando** hasta que el destino quede disponible.

Multiacción admite 50 tarjetas, con un límite combinado de 500 pulsaciones objetivo por segundo. Las acciones comparten el cursor y las de ratón esperan su turno para moverlo. El bloqueo requiere la misma posición fija en todas las acciones de ratón de la sesión. El Autoclicker y Multiacción se ejecutan de forma mutuamente excluyente.

La frecuencia muestra comienzos de acciones completadas. Multiacción registra cada bajada enviada o paso de rueda como una pulsación. Un doble clic completo suma una acción y dos pulsaciones. Una pulsación interrumpida puede contar sin completar una acción. La recepción se puede medir en la aplicación de destino. Usa la automatización en destinos autorizados.

Las preferencias se guardan en `%LOCALAPPDATA%\ZAREK\AutoClickerPro\preferences.json`. Multiacción permite importar y exportar las tarjetas en JSON. La ejecución siempre se restaura detenida. El programa funciona localmente, sin cuentas ni telemetría de uso.

## Compilar, probar y empaquetar

Abre `Zarek.AutoClicker.sln` en Visual Studio 2026 con **Desarrollo de escritorio de .NET** y selecciona `Zarek.AutoClicker.Desktop` como proyecto de inicio. En Visual Studio Code abre la raíz y usa **Depurar ZAREK** con las extensiones C# y C# Dev Kit.

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
dotnet restore Zarek.AutoClicker.sln
dotnet build Zarek.AutoClicker.sln -c Release --no-restore
dotnet test Zarek.AutoClicker.sln -c Release --no-build
& .\distribution\Portable\Publish.ps1 -RuntimeVersion 10.0.15
```

La verificación se realizó en Windows 11 x64. Windows 10 22H2 x64 es un objetivo pendiente de prueba. [Compatibilidad oficial de .NET en Windows](https://learn.microsoft.com/dotnet/core/install/windows)

[Validación y capturas](docs/VALIDATION-0.2.2.md) · [Arquitectura](docs/ARCHITECTURE.md) · [Diseño](docs/DESIGN-SYSTEM.md) · [Cambios](CHANGELOG.md)
