# Validación de ZAREK AUTO CLICKER PRO 0.2.1

La corrección parte de `3999c38`, la versión 0.2.0 del PR #2. La comparación se realizó en Windows 11 x64, con .NET 10, un receptor local WPF y una copia de los binarios de cada versión. [PR #2](https://github.com/zarek-cod/zarek-auto-clicker-pro/pull/2) · [Validación de la v0.2.0](VALIDATION.md)

## Causas comprobadas

| Escenario | 0.2.0 | 0.2.1 |
|---|---|---|
| Iniciar desde la tarjeta con el puntero sobre el botón | La primera bajada apuntó a ZAREK. El adaptador de prueba la interceptó y el receptor quedó en cero. | La tarjeta mostró **Esperando** y el adaptador no recibió pulsaciones dirigidas a ZAREK. Tras desplazar el puntero al receptor llegaron 12 clics. |
| Evento F8 con un campo editable enfocado | El controlador descartó el evento sin aviso. El receptor quedó en cero. | El controlador aceptó la tecla de función y el receptor recibió 4 clics. El evento marcado como inyectado se descartó. |
| Inicio y detención con el programa en la bandeja y escucha habilitada | El inicio y la detención globales e individuales funcionaron en la sonda. | Se mantuvo el funcionamiento en los mismos casos. |

La prueba del botón activó el control WPF por UI Automation y colocó el cursor en su posición de pantalla. La prueba de F8 y la de bandeja modelaron eventos en la entrada del controlador y contaron las salidas nativas en el receptor. Esto separa la lógica del controlador de la comprobación física del dispositivo. [Registro de la v0.2.0](raton-base-v0.2.0.json) · [Registro de la v0.2.1](raton-v0.2.1.json)

El intervalo de 8 ms con pulsación de 8 ms produjo 32 bajadas y 32 subidas en ambas versiones cuando el cursor se encontraba sobre el receptor. No se reprodujo un conflicto con el clic físico de inicio ni un fallo por `GetAsyncKeyState`. La comprobación de entrada ya pulsada se conserva y ahora aparece como conflicto físico en la tarjeta. Windows documenta que las entradas ya pulsadas pueden interferir con `SendInput`. [SendInput](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-sendinput) · [GetAsyncKeyState](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-getasynckeystate)

La revisión también encontró que el armado podía depender de un borrador inválido o de un atajo ajeno al inicio. La escucha ahora se habilita si la parada de emergencia está disponible. Los conflictos se notifican al armar y se comprueba el atajo utilizado al iniciar. Las teclas de función pueden usarse con un campo enfocado, mientras el texto normal conserva su entrada en el editor. La bandeja muestra el estado de escucha cuando la automatización está en reposo.

## Recepción nativa y seguridad

La sonda comprueba el HWND de destino antes de cada envío. El receptor registró mensajes Win32 de bajada y subida, que se compararon con los tiempos y las posiciones de cada acción.

| Caso | Bajadas / subidas recibidas |
|---|---:|
| Izquierdo, 8 ms de intervalo y 8 ms de pulsación | 32 / 32 |
| Izquierdo, 8 ms de intervalo y 2 ms de pulsación | 32 / 32 |
| Izquierdo, 10 ms | 32 / 32 |
| Izquierdo, 100 ms | 6 / 6 |
| Izquierdo, 500 ms | 3 / 3 |
| Seguir cursor, dos posiciones en el mismo receptor | 9 / 9 |
| Confinamiento y parada de emergencia del motor con cuatro entradas pendientes | 4 / 4 |

La sesión mixta completó seis repeticiones por entrada con **1**, **6**, **B**, botones izquierdo, derecho, central, X1 y X2, y rueda. Los ocho controles de presión registraron 48 bajadas y 48 subidas en total. La rueda registró 6 pasos. Las acciones de puntero usaron dos coordenadas fijas. En la prueba de emergencia se verificó durante la pulsación que el cursor estaba confinado y, tras la parada, que se recuperó el rectángulo original bajo supervisión del proceso auxiliar.

El planificador permanece centralizado. Una tarjeta de puntero espera por orden de llegada, indica el motivo y conserva el turno hasta liberar el botón o terminar el clic doble. Los límites siguen siendo 5 ms de intervalo, 1 ms de pulsación y 500 pulsaciones objetivo por segundo.

## Reproducir las pruebas

Desde la raíz del repositorio:

```powershell
dotnet restore Zarek.AutoClicker.sln
dotnet build Zarek.AutoClicker.sln -c Release --no-restore
dotnet test Zarek.AutoClicker.sln -c Release --no-build
$sonda = '.\tests\Zarek.AutoClicker.DesktopProbe\bin\Release\net10.0-windows\Zarek.AutoClicker.DesktopProbe.exe'
& $sonda --multi-pointer "$PWD\artifacts\raton-v0.2.1.json"
& $sonda --multi-fix-visual "$PWD\artifacts\capturas-v0.2.1"
```

Release compiló con 0 advertencias y 0 errores. Pasaron las **52 pruebas**, incluidas las 48 existentes y cuatro regresiones de espera, orden del cursor, conflicto físico y tiempos. [Comprobaciones del PR](https://github.com/zarek-cod/zarek-auto-clicker-pro/pull/3/checks)

### Hardware

`--multi-hardware` se intentó en el escritorio local. El primer intento se detuvo al perder el foco y el segundo terminó sin registrar clics durante los pasos físicos. La recepción de pulsaciones físicas queda pendiente de confirmación. La sonda registra por separado los eventos esperados del hook y su marca de inyección.

`--multi-hardware "informe.json"` abre una ventana local y minimiza una instancia de prueba de ZAREK. Mantén el receptor en primer plano y usa el dispositivo físico cuando la ventana lo indique. La sonda comprueba F8/F9 para inicio y parada individual, número 2 para clic derecho, F11/F5 globales, letra H en modo Mantener, botón lateral X1 y Ctrl + Shift + F10.

Para probar el botón **Elegir en pantalla**, configura un botón de ratón en Multiacción, selecciona **Posición fija**, pulsa **Elegir en pantalla** y marca un punto de un receptor local con el ratón. Comprueba X e Y y luego inicia la tarjeta. Para el Autoclicker, habilita la escucha en segundo plano, minimiza ZAREK y usa F6/F7 sobre el mismo receptor, o los atajos que hayas asignado. Prueba el clic de activación físico con la tarjeta en **Seguir el cursor** y lleva el ratón al receptor.

## Capturas y portables

Capturas generadas desde la ventana WPF real, con preferencias de prueba y el adaptador de la sonda.

- [Tarjetas de ratón y teclado](capturas-v0.2.1/01-tarjetas-raton-y-teclado.png)
- [Mensaje de duración incompatible](capturas-v0.2.1/02-duracion-incompatible.png)
- [Rueda con opciones de posición](capturas-v0.2.1/03-tarjeta-rueda.png)
- [Conversión de rueda a teclado](capturas-v0.2.1/04-conversion-a-teclado.png)

`distribution/Portable/Publish.ps1 -RuntimeVersion 10.0.15` generó el ZIP autocontenido de 72,42 MiB y el ligero de 2,16 MiB en `artifacts/v0.2.1/`. Se recompusieron ambos SHA-256 y se verificaron la versión de los ejecutables y los avisos de cada paquete. Extrae el ZIP elegido y abre `Zarek.AutoClicker.Desktop.exe`. La variante ligera requiere el entorno de escritorio de .NET 10 x64. [Hashes SHA-256](SHA256SUMS-v0.2.1.txt)
