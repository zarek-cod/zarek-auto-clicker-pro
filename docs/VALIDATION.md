# Validación de ZAREK AUTO CLICKER PRO 0.2.0

Windows 11 Pro x64, compilación 26300, Intel Core Ultra 9 275HX con 24 procesadores lógicos, SDK 10.0.404 y .NET Desktop 10.0.15. La rama se creó desde `cd8ccfe` de la v0.1.1. El PR #2 tiene por base la rama del PR #1, que sigue abierto. [PR #2](https://github.com/zarek-cod/zarek-auto-clicker-pro/pull/2) · [Validación de la v0.1.1](https://github.com/zarek-cod/zarek-auto-clicker-pro/blob/cd8ccfe/docs/VALIDATION.md)

## Compilación y pruebas

Se ejecutaron `dotnet restore Zarek.AutoClicker.sln`, `dotnet build Zarek.AutoClicker.sln -c Release --no-restore` y `dotnet test Zarek.AutoClicker.sln -c Release --no-build`. Release compiló con 0 advertencias y 0 errores. Pasaron **48 pruebas**. Se conservaron las 36 de la v0.1.1 y se añadieron 12 de concurrencia, vencimientos, límites, conflictos, liberación, confinamiento, fallos de espera, migración y JSON. Windows Actions ejecuta la compilación y las pruebas unitarias. Las sondas con ventana se ejecutaron en el equipo local. [Comprobaciones del PR](https://github.com/zarek-cod/zarek-auto-clicker-pro/pull/2/checks)

## Carga del planificador

Primero se corrieron 200 repeticiones por tarjeta con un reloj simulado que avanza al vencimiento. Los seis escenarios de 1, 3, 5, 10, 20 y 50 tarjetas completaron **17 800 pulsaciones** en total. No hubo vencimientos omitidos ni entradas pendientes. La prueba con 50 tarjetas completó 10 000 pulsaciones, con 45,01 MiB residentes y 20,74 MiB privados al terminar. Los tiempos de ejecución del reloj simulado corresponden al modelo. [Resultados por acción y recursos del proceso](carga-simulada-v0.2.0.json)

La sonda nativa alternó intervalos de 90 a 114 ms, retenciones de 2 a 14 ms y retrasos de 0 a 2 ms. Antes de cada bajada comprobó que su propio HWND estaba en primer plano. La ventana registró las bajadas y subidas con Win32. La tabla usa la segunda serie, en la que los hilos se observaron una vez por escenario. CPU es tiempo de procesador de la sonda completa durante el periodo indicado. La columna de frecuencia suma las cadencias individuales. El desfase de los primeros mensajes y las muestras cortas pueden mover esa suma respecto al objetivo. [Resultados nativos por tarjeta](carga-nativa-v0.2.0.json)

| Tarjetas | Hz objetivo / enviados / recibidos | Bajadas y subidas recibidas | Atraso máx. | CPU / duración | Memoria residente / privada | Hilos observados |
|---:|---:|---:|---:|---:|---:|---:|
| 1 | 11,11 / 11,14 / 11,19 | 16 / 16 | 3,73 ms | 234,4 ms / 1,38 s | 108,63 / 69,01 MiB | 20 |
| 3 | 31,33 / 31,33 / 31,34 | 48 / 48 | 0,61 ms | 234,4 ms / 1,56 s | 111,04 / 70,41 MiB | 20 |
| 5 | 49,36 / 49,36 / 49,37 | 80 / 80 | 0,77 ms | 15,6 ms / 1,74 s | 111,85 / 71,11 MiB | 21 |
| 10 | 98,73 / 98,77 / 98,88 | 160 / 160 | 1,66 ms | 109,4 ms / 1,76 s | 113,23 / 72,53 MiB | 21 |
| 20 | 197,45 / 197,71 / 198,03 | 320 / 320 | 4,00 ms | 187,5 ms / 1,76 s | 115,88 / 74,97 MiB | 21 |
| 50 | 493,63 / 495,77 / 499,34 | 800 / 800 | 13,29 ms | 375,0 ms / 1,75 s | 119,61 / 78,71 MiB | 21 |

La sonda no registró omisiones ni entradas retenidas al finalizar. En la cancelación de emergencia del motor, el destino recibió las tres liberaciones. El trabajador terminó en **16,0 ms** desde la orden. La v0.2.0 conserva el intervalo mínimo de 5 ms y la pulsación mínima de 1 ms. El techo operativo es de 500 pulsaciones objetivo por segundo y 50 tarjetas. La prueba nativa se acerca al techo con teclado. El ratón comparte la posición global y sus acciones pueden reprogramarse. Los campos admiten microsegundos y la puntualidad efectiva depende de Windows y de la carga.

## Reposo con la aplicación visible

Se midió el ejecutable sin cliente de UI Automation ni trazas. Se registró el tiempo hasta el título de la ventana, se esperaron tres segundos y se midieron cinco segundos de reposo sin accionar controles. Las versiones anteriores se midieron en orden 0.1.0, 0.1.1, 0.1.1 y 0.1.0. Después del empaquetado se repitió el protocolo con ambos portables 0.2.0.

| Versión | Arranque | CPU en 5 s | Memoria residente | Memoria privada | Hilos |
|---|---:|---:|---:|---:|---:|
| 0.1.0 autocontenida | 852–1 241 ms | 0 ms en ambas | 159,27–159,55 MiB | 111,27–112,28 MiB | 16 |
| 0.1.1 autocontenida | 822–1 202 ms | 0 ms en ambas | 146,93–166,01 MiB | 95,09–108,70 MiB | 16 |
| 0.2.0 autocontenida | 864–938 ms | 0 ms en ambas | 148,06–167,88 MiB | 96,67–109,87 MiB | 16 |
| 0.2.0 ligera | 872 ms | 0 ms | 148,78 MiB | 97,54 MiB | 16 |

Windows no contabilizó CPU en estas muestras. El aumento con ventana visible informado en la v0.1.1 no se reprodujo. La traza anterior mostró actividad en UI Automation y Dispatcher. La revisión de la v0.2.0 verificó que el temporizador de UI solo se habilita durante una sesión, una captura o la liberación de un gesto consumido. Las estadísticas llegan por lotes y los campos avanzados se crean al desplegar la tarjeta. Se conservó la accesibilidad. La muestra es corta y corresponde a reposo. [Muestras de 0.1.0 y 0.1.1](reposo-anterior-v0.2.0.json) · [Muestras de 0.2.0](reposo-portables-v0.2.0.json)

## Capturas de WPF

La sonda abrió la ventana real de producción y la renderizó a PNG con preferencias temporales. Los estados de captura se establecieron en el modelo de vista. El conflicto pasó por el mismo validador que la captura real. Las capturas en ejecución usaron el motor con un adaptador de salida de prueba.

- [Sin acciones](capturas-v0.2.0/01-sin-acciones.png), [una](capturas-v0.2.0/02-acciones-1.png), [tres](capturas-v0.2.0/03-acciones-3.png) y [seis tarjetas](capturas-v0.2.0/04-acciones-6.png) con [la parte inferior desplazada](capturas-v0.2.0/04b-acciones-6-desplazadas.png).
- [Cápsula en escucha](capturas-v0.2.0/05-capsula-en-captura.png), [botón de ratón asignado](capturas-v0.2.0/06-boton-del-raton-asignado.png) y [duplicado rechazado](capturas-v0.2.0/07-entrada-duplicada.png).
- [Opciones avanzadas](capturas-v0.2.0/08-tiempos-avanzados.png) y [controles de posición fija](capturas-v0.2.0/09-coordenadas-fijas.png).
- [Tres acciones activas](capturas-v0.2.0/10-en-ejecucion.png), [detención individual](capturas-v0.2.0/11-detencion-individual.png) y [Autoclicker](capturas-v0.2.0/14-autoclicker.png).
- [Ventana compacta](capturas-v0.2.0/12-ventana-compacta.png) y geometría en DIP equivalente a [125 %](capturas-v0.2.0/13-disposicion-dpi-125.png), [150 %](capturas-v0.2.0/13-disposicion-dpi-150.png) y [200 %](capturas-v0.2.0/13-disposicion-dpi-200.png). Estas imágenes usan el DPI real del monitor local con el espacio de trabajo reducido en DIP.

## Reproducción y validaciones físicas pendientes

El ejecutable de `tests/Zarek.AutoClicker.DesktopProbe/bin/Release/net10.0-windows/` acepta `--multi-load "informe.json"`, `--multi-native "informe.json"` y `--multi-visual "directorio-de-capturas"`. Durante `--multi-native`, mantén su ventana en primer plano y deja el teclado y el ratón libres hasta que se cierre.

1. En una sesión desarmada abre Multiacción y pulsa una cápsula. Usa una letra física, una tecla del numérico, un botón lateral y cada dirección de rueda. Repite con Esc y con diez segundos de espera. Confirma que el clic que activó la cápsula no se asigna.
2. En un escritorio aislado y con una ventana propia de validación, inicia tres teclas de salida distintas. Presiona físicamente una de ellas. Comprueba que su tarjeta se detiene, que la subida física la libera y que las otras dos siguen funcionando. Pulsa físicamente Ctrl + Shift + F10 y verifica las liberaciones restantes.
3. En un escritorio aislado con dos monitores, configura un punto negativo mediante la mira. Cruza monitores con DPI distinto y valida X/Y. Inicia dos acciones fijas con puntos distintos sin bloqueo y luego intenta armarlas con bloqueo. Para confirmar la recuperación, repite con un único bloqueo y ensaya bloqueo de sesión, suspensión, desconexión de monitor y cierre forzado.
4. Abre ambas ediciones en Windows 10 22H2 x64. Verifica restauración desde bandeja, alto contraste y una prueba prolongada de 50 tarjetas con carga de escritorio representativa.

La clasificación de cambios del escritorio, la cancelación y el mecanismo del cursor tienen cobertura automatizada. Quedan pendientes los pasos físicos anteriores y el DPI mixto real.

## Portables

`distribution/Portable/Publish.ps1 -RuntimeVersion 10.0.15` creó y verificó ambos ZIP. Se abrieron los dos ejecutables 0.2.0. Se volvieron a calcular los SHA-256 y se verificaron ejecutable, runtime y avisos de cada ZIP.

| Edición | Archivo dentro de `artifacts/v0.2.0/` | Tamaño |
|---|---|---:|
| Autocontenida | `ZAREK-AutoClicker-Pro-0.2.0-win-x64-autocontenido.zip` | 75 938 167 bytes (72,42 MiB) |
| Ligera | `ZAREK-AutoClicker-Pro-0.2.0-win-x64-ligero.zip` | 2 261 105 bytes (2,16 MiB) |

[Hashes SHA-256](SHA256SUMS-v0.2.0.txt)
