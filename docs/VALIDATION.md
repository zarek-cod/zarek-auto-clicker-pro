# Validación de la fase 1

Validación del 27 de noviembre de 2026 en Windows 11 Pro x64, compilación 26300, con Intel Core Ultra 9 275HX de 24 procesadores lógicos, SDK 10.0.404 y runtime .NET Desktop 10.0.15. El encargo ZAREK ELECTRIC llegó como texto adjunto y se aplicó al diseño. El archivo `PROMPT-CODEX-FASE-1-ZAREK-ELECTRIC.md` que menciona el encargo no estaba en la carpeta.

## Compilación y pruebas

| Comando | Resultado |
|---|---|
| `dotnet restore Zarek.AutoClicker.sln` | Restauración correcta |
| `dotnet build Zarek.AutoClicker.sln -c Release --no-restore` | 0 errores y 0 advertencias |
| `dotnet test Zarek.AutoClicker.sln -c Release --no-build` | 20 casos aprobados |
| `& .\distribution\Portable\Publish.ps1 -RuntimeVersion 10.0.15` | Carpeta y ZIP autocontenidos para win-x64 |

Se verificaron 483 entradas en el ZIP, entre ellas el ejecutable, CoreCLR, WPF y los avisos. Su SHA-256 es `BF8DB13809DCDF4D931EB5638FDB71AB99030BF75A87FBCDB6B5E26A88CAC520`.

La compilación detectó al principio problemas en las referencias entre diccionarios WPF. Se corrigieron y se comprobó el arranque real. La advertencia `WFO0003` se suprime para este proyecto WPF porque Per-Monitor V2 está declarado deliberadamente en el manifiesto. Windows Forms se usa para la bandeja y la enumeración de pantallas.

La solución, `global.json` y las tareas de `.vscode/` están en la raíz. Los cinco proyectos y los recursos WPF se añadieron bajo `src/`. Las tres suites y la sonda se añadieron en `tests/`. El empaquetado se reproduce con `distribution/Portable/Publish.ps1`.

Las pruebas unitarias cubren la composición de tiempos, rangos, conflictos, identidad de teclas, límites de clic doble, recuperación de JSON, repeticiones, retraso, cancelación, liberación y captura. La prueba del motor con cursor simulado verifica que el límite de tiempo empieza después de adquirir la restricción.

## Interfaz y ventanas nativas

Se abrió la aplicación y el portable en Windows 11. En el portable se comprobó que se muestra **Presiona una tecla o botón…** al activar la cápsula sin asignarle el gesto de apertura. F9 inyectada se ignoró y, tras diez segundos, se conservó la asignación previa. Se observó el armado y desarmado desde la interfaz, y que la combinación de emergencia inyectada no desarmó la aplicación.

Se revisaron las vistas de [Autoclicker](capturas/01-autoclicker.png), [Configuración](capturas/02-configuracion.png) y [Acerca de](capturas/03-acerca-de.png), el flujo en [una columna a 790 × 600](capturas/04-ventana-estrecha.png) y la vista con [tiempos avanzados y posición fija](capturas/05-posicion-y-tiempos.png). Las imágenes provienen de la ventana WPF real usando el perfil inicial de la sonda visual. La sonda renderiza fuera del escritorio visible y usa preferencias temporales. El perfil inicial permite mostrar F6/F7 aunque la instalación de prueba ya tenga asignaciones personalizadas.

La sonda `tests/Zarek.AutoClicker.DesktopProbe` ejecutó `SendInput` únicamente contra su propia ventana. Exigió que permaneciera en primer plano y comprobó el punto fijo antes de enviar los clics. Hizo una reserva real de Ctrl + Shift + F10 y detectó su conflicto desde otro HWND. El motor completó repeticiones exactas y clics dobles. Se leyó el rectángulo de `ClipCursor` antes, durante y después de la prueba y se comprobó su liberación normal y tras cancelar una pulsación pendiente. La sonda reconoció 768 eventos inyectados y la captura descartó todos. [Salida de la sonda](pruebas-nativas.txt)

### Mediciones

| Ensayo | Acciones / pares recibidos | p50 / p95 entre comienzos | Tiempo de muestra | CPU del proceso | Residente |
|---|---:|---:|---:|---:|---:|
| Sonda en reposo | 0 / 0 | — | 3,00 s | 187,5 ms | 108,6 MiB |
| Teclado, objetivo 100 ms | 30 / 30 | 100,077 / 100,279 ms | 3,032 s | 250,0 ms | 111,1 MiB |
| Teclado, objetivo 20 ms | 100 / 100 | 20,055 / 20,135 ms | 2,120 s | 171,9 ms | 110,8 MiB |
| Teclado, objetivo 5 ms | 240 / 240 | 5,030 / 5,120 ms | 1,335 s | 250,0 ms | 111,9 MiB |
| Ratón, doble fijo | 6 / 12 | 42,673 / 60,630 ms | 0,671 s | 125,0 ms | 112,8 MiB |
| Ratón, bloqueo seguro | 1 / 1 | — | 0,384 s | 15,6 ms | 113,3 MiB |

El cronómetro QPC toma muestras inmediatamente antes de cada envío de bajada. En clic doble aparecen intervalos dentro y entre pares, por eso esos percentiles mezclan dos poblaciones. La ventana contó las bajadas y subidas que recibió. El tiempo incluye una espera breve para procesar los mensajes finales. La CPU y la memoria corresponden al proceso de la sonda WPF, incluido el observador durante el reposo. Son muestras del equipo de prueba.

Para repetir la prueba interactiva, compila la solución y ejecuta los comandos desde la raíz. Deja que la sonda conserve el primer plano durante la prueba nativa.

```powershell
$probe = Resolve-Path 'tests/Zarek.AutoClicker.DesktopProbe/bin/Release/net10.0-windows/Zarek.AutoClicker.DesktopProbe.exe'
$report = Join-Path (Resolve-Path 'artifacts') 'pruebas-nativas.txt'
Start-Process -FilePath $probe -ArgumentList ('"{0}"' -f $report) -Wait
$captures = Join-Path (Resolve-Path 'artifacts') 'capturas'
Start-Process -WindowStyle Hidden -FilePath $probe -ArgumentList ('--visual "{0}"' -f $captures) -Wait
```

## Alcance y dependencias

- La compatibilidad con Windows 10 22H2, el DPI mixto en varios monitores, alto contraste en una sesión física, los botones laterales en hardware, la captura física de extremo a extremo, la pulsación física de emergencia, el ciclo de restauración de la bandeja y la recuperación tras terminación forzada requieren validación adicional. Se probaron coordenadas negativas y los estados de captura con eventos simulados. La integración nativa verificó el filtrado de eventos inyectados, la reserva real y la parada del motor.
- Los botones adicionales se admiten cuando Windows los expone como botones estándar o como teclas. Los botones de ratón usados como atajos son observados sin exclusividad. Windows puede rechazar combinaciones o envíos según sus reservas y nivel de integridad. [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey) · [SendInput](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-sendinput)
- El cursor tiene una salvaguarda local que comprueba el rectángulo propio e intenta liberarlo en caso de salida anormal. El alcance de la recuperación depende de que el auxiliar siga vivo y pueda acceder al escritorio. El restablecimiento se comprobó durante finalización normal y cancelación.
- El portable incluye .NET Desktop 10.0.15, sus avisos de licencia y de terceros en `legal/runtime/` y los borradores originales en `legal/`. MSTest 4.0.2 se usa solo para pruebas. El logotipo es el archivo aportado y sigue pendiente un `app.ico` de marca. No se añadieron fuentes redistribuibles. El ZIP local se entrega sin firma.
- Windows 10 22H2 continúa como objetivo técnico. El soporte oficial de .NET depende de la edición y el ciclo de vida de Windows. [Compatibilidad oficial](https://learn.microsoft.com/dotnet/core/install/windows)
