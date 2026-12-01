# Validación de ZAREK AUTO CLICKER PRO 0.2.2

Rama `fix/v0.2.2-critical-input`, basada en `c9b7fef` de la v0.2.1. Compilación y pruebas en Windows 11 x64 con .NET 10. [PR base](https://github.com/zarek-cod/zarek-auto-clicker-pro/pull/3) · [Validación de la v0.2.1](VALIDATION-0.2.1.md)

## Qué causaba los síntomas

| Síntoma | Hallazgo | Corrección |
|---|---|---|
| Clic y aviso de cursor limitado | El aviso provenía de la adquisición de un bloqueo explícito cuando Windows ya tenía una región activa. La configuración disponible en la auditoría tenía el bloqueo desactivado. La preferencia de ese intento anterior no estaba disponible. | Seguir el cursor solo envía pulsaciones. Posición fija sin bloqueo comprueba la región y verifica el punto después del movimiento. La opción de bloqueo rechaza un confinamiento existente y explica cómo elegir el modo sin bloqueo. |
| La mira no conservaba X/Y | La prueba mostró que la antigua ventana de superposición quitaba el foco al abrirse. En v0.2.1, `SetActive(false)` cancelaba la captura antes de que se aplicara la coordenada. | La mira crea superficies que se muestran sin activación. La selección explícita sigue disponible hasta que se captura el punto, vence el plazo o se cancela. El clic usa la coordenada física del evento. El atajo lee la posición actual con Win32. |
| El atajo de inicio no respondía o parecía ocupado | La escucha en segundo plano estaba desactivada en las preferencias consultadas. Las teclas configuradas de control estaban libres al comprobarlas. También se reprodujo un conflicto real con un segundo HWND. La configuración anterior comprobaba atajos ajenos al editar una asignación y no distinguía una reserva temporal pendiente de liberar. | Se comprueba la asignación cambiada y se informa por separado del rechazo interno o de Windows. Cada comprobación temporal se libera antes de reutilizar su identificador. Se conserva el armado manual y la escucha optativa. |
| Límite alcanzado tras una pulsación | La tarjeta de clic izquierdo tenía intervalo de 9 001 µs, duración de 8 000 µs, repeticiones ilimitadas y un máximo guardado de **1 µs**. El vencimiento permitió la bajada y obligó a liberar antes de completar la acción. | La tarjeta indica el máximo en µs, avisa si vencerá antes de completar la primera acción y ofrece **Quitar límite**. Cero deja la acción sin límite. La migración preserva los valores escritos. |

Las capturas aportadas como referencia no estaban incluidas en el adjunto recibido. Los datos anteriores proceden de la lectura de preferencias, la revisión del código y las pruebas descritas. [ClipCursor](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-clipcursor) · [SetCursorPos](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setcursorpos) · [WM_MOUSEACTIVATE](https://learn.microsoft.com/windows/win32/inputdev/wm-mouseactivate) · [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey)

## Resultados nativos

El receptor contó mensajes Win32 y verificó el HWND antes de cada bajada automatizada. Las restricciones de prueba fueron adquiridas por la propia sonda y protegidas por el supervisor independiente. [Registro de recepción y métricas](entrada-nativa-v0.2.2.json)

| Caso | Resultado recibido |
|---|---|
| Clic izquierdo con intervalo de 9 001 µs y pulsación de 8 ms | 32 bajadas y 32 subidas |
| Límite de 1 µs | 1 bajada y 1 subida. El planificador registró 1 pulsación, 0 acciones completas y motivo Límite |
| Tiempo máximo cero y repetición ilimitada | La sonda esperó al menos 12 bajadas antes de solicitar la parada. Recibió una subida por cada bajada |
| Ventanas normal, maximizada y de pantalla completa sin bordes con región restringida | En cada presentación llegaron 4 pares en Seguir el cursor y 4 pares en un punto fijo permitido |
| Punto inaccesible y segundo confinamiento en las tres presentaciones | Cero entradas enviadas. La región original de cada prueba quedó intacta hasta que su propietario la liberó |
| Teclas 1, 6 y B, botones izquierdo, derecho, central, X1 y X2, y rueda | Seis repeticiones por entrada. 48 bajadas y 48 subidas de botones y teclas, más 6 pasos de rueda |
| Parada de emergencia del motor | Cuatro liberaciones en el receptor. El supervisor restauró el área permitida del cursor |
| Inicio desde la tarjeta con el puntero sobre ZAREK | Esperó hasta moverlo al receptor. Después entregó 12 clics |
| Inicio por atajo al arrancar en frío, con escucha guardada y ZAREK minimizado | Cuatro clics en el receptor tras un evento de atajo modelado |
| Inicio y detención globales e individuales, con ZAREK minimizado | Los eventos modelados iniciaron clics nativos y detuvieron ambos ámbitos |
| Selección ante un cambio de foco real | La mira mantuvo el foco inicial al mostrarse. Después de ceder el foco al receptor, el atajo modelado leyó X/Y de Windows y guardó exactamente esos valores. Esc modelado dejó la coordenada guardada intacta |
| Comprobación de atajos nativa | Un HWND del banco reservó el atajo y Windows devolvió 1409. Tras liberarlo, fue posible asignarlo y comprobarlo dos veces seguidas |

En el selector, las entradas etiquetadas como inyectadas se rechazaron. El clic sobre el botón se activó mediante su control WPF. El atajo de la mira y los disparadores se modelaron en la frontera del controlador, y la posición y la recepción de sus salidas fueron nativas. La pulsación física de esos gestos requiere repetir la prueba con teclado o ratón conectados.

## Pruebas de regresión y reproducción

La compilación Release terminó con 0 advertencias y 0 errores. Pasaron **58 pruebas**, 52 anteriores y seis regresiones. Los casos añadidos cubren coordenadas físicas negativas, límites exclusivos de región, filtrado de entradas inyectadas, límite de 1 µs frente a cero, el clic sobre controles de ZAREK, migración v3 y rotación de registros. Las sondas comprueban el foco y el HWND receptor.

```powershell
dotnet build Zarek.AutoClicker.sln -c Release --no-restore
dotnet test Zarek.AutoClicker.sln -c Release --no-build
$sonda = '.\tests\Zarek.AutoClicker.DesktopProbe\bin\Release\net10.0-windows\Zarek.AutoClicker.DesktopProbe.exe'
& $sonda --critical-native "$PWD\artifacts\entrada-nativa-v0.2.2.json"
& $sonda --critical-visual "$PWD\artifacts\capturas-v0.2.2"
```

Para la prueba física, ejecuta la misma sonda con `--multi-hardware "informe.json"` y sigue las instrucciones de su ventana. Para probar X/Y con un clic físico, crea una tarjeta de ratón, elige **Posición fija**, pulsa **Elegir en pantalla** y haz clic dentro de una ventana de pruebas. Confirma la coordenada en la tarjeta y repite con el atajo configurado. Usa Esc en una tercera selección y comprueba que la posición anterior se conserva.

Se validaron ventanas locales de igual nivel de integridad. Aplicaciones externas o juegos pueden descartar las entradas simuladas o usar otro mecanismo de entrada. Windows también aplica UIPI y el código de error de `SendInput` por sí solo no identifica ese bloqueo. Quedan pendientes la validación de los atajos y la captura con hardware y la comprobación en destinos de terceros. [SendInput](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-sendinput)

## Diagnóstico, capturas y archivos

**Configuración → Diagnóstico técnico** muestra el motor, la escucha, los atajos, la región del cursor, los tiempos efectivos, los eventos y el último código de Windows. El botón Copiar diagnóstico lleva el informe al portapapeles. Los errores técnicos se guardan en `%LOCALAPPDATA%\ZAREK\AutoClickerPro`, en dos archivos de hasta 64 KiB. Los registros excluyen el historial de teclas y los nombres de las tarjetas.

- [Límite de 1 µs y aviso](capturas-v0.2.2/01-limite-de-un-microsegundo.png)
- [Posición fija sin límite de tiempo](capturas-v0.2.2/02-posicion-fija-sin-limite.png)
- [Diagnóstico y atajo del selector](capturas-v0.2.2/03-diagnostico-y-atajo-de-posicion.png)

Los ZIP se generaron con `distribution/Portable/Publish.ps1 -RuntimeVersion 10.0.15` en `artifacts/v0.2.2/`. El autocontenido pesa 72,43 MiB y el ligero 2,17 MiB. Se verificaron los SHA-256, los avisos y el arranque de ambos ejecutables. El archivo de preferencias del usuario conservó su hash durante la prueba. Extrae la edición deseada y ejecuta `Zarek.AutoClicker.Desktop.exe`. [Hashes SHA-256](SHA256SUMS-v0.2.2.txt)
