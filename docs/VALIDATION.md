# Validación de ZAREK AUTO CLICKER PRO 0.1.1

Windows 11 Pro x64, compilación 26300. Intel Core Ultra 9 275HX con 24 procesadores lógicos. SDK 10.0.404 y .NET Desktop 10.0.15. Se abrió el ejecutable real de ambas ediciones. La rama partió de `main` con el árbol limpio. [Validación de la versión anterior](https://github.com/zarek-cod/zarek-auto-clicker-pro/blob/v0.1.0/docs/VALIDATION.md)

## Compilación, pruebas y seguridad

`dotnet restore Zarek.AutoClicker.sln`, `dotnet build Zarek.AutoClicker.sln -c Release --no-restore` y `dotnet test Zarek.AutoClicker.sln -c Release --no-build` completados. Ambas versiones compilaron con 0 errores y 0 advertencias. Se pasó de 20 a 36 pruebas aprobadas. La supresión de `WFO0003` se conserva para el manifiesto WPF Per-Monitor V2. GitHub Actions ejecuta las pruebas unitarias en Windows y deja las sondas interactivas para el equipo local.

Antes, cualquier F10 de bajada actualizaba una marca global y podía enmascarar durante un segundo una notificación de emergencia sin correlación. Ahora el hook y el registro de emergencia comparten un hilo Win32. La sonda confirmó que Ctrl + Shift + F10 inyectada deja vigente la reserva. Los tests cubren correlación, combinaciones físicas representadas por eventos controlados, cancelación y liberación. Windows rechazó F6 con error 1409 durante la sonda visual y la aplicación bloqueó el inicio. El ensayo visual activo se repitió con asignaciones de prueba.

## Ventana local de temporización

La sonda solo envió F9 mientras su ventana conservó el primer plano. QPC registró comienzos enviados y recibidos para calcular Hz. El receptor contó bajadas y subidas. Se envió un paso de rueda en cada sentido y la ventana confirmó ambos. [Resultados crudos, incluidos tiempos de muestra, memoria e hilos](timing-v0.1.1.txt)

| Intervalo | Hz objetivo | Hz enviados / recibidos | Pares enviados / recibidos | p50 / p95 | CPU de la sonda |
|---:|---:|---:|---:|---:|---:|
| 100 ms | 10 | 10,0 / 10,1 | 16 / 16 | 100,074 / 100,195 ms | 234,4 ms |
| 50 ms | 20 | 20,0 / 20,0 | 32 / 32 | 50,020 / 50,383 ms | 109,4 ms |
| 20 ms | 50 | 50,0 / 50,0 | 80 / 80 | 20,014 / 20,326 ms | 109,4 ms |
| 10 ms | 100 | 100,0 / 100,0 | 160 / 160 | 10,012 / 10,254 ms | 93,8 ms |
| 5 ms | 200 | 199,9 / 200,1 | 320 / 320 | 5,059 / 5,219 ms | 296,9 ms |
| 2 ms | 500 | 433,1 / 433,3 | 800 / 800 | 2,256 / 2,511 ms | 531,2 ms |
| 1 ms | 1 000 | 815,6 / 816,1 | 1 000 / 1 000 | 1,192 / 1,466 ms | 500,0 ms |
| 500 µs | 2 000 | 1 125,6 / 1 126,7 | 1 000 / 1 000 | 0,845 / 1,078 ms | 312,5 ms |

Los tres ensayos por debajo de 5 ms fueron experimentales. Los dos más cortos además usaron pulsaciones inferiores a 1 ms. A 5 ms la v0.1.0 había medido p50 de 5,030 ms y p95 de 5,120 ms en 240 acciones. La v0.1.1 mantiene el **mínimo operativo de 5 ms** y **200 Hz como máximo objetivo validado**. Los ensayos más rápidos quedaron por debajo de sus objetivos.

## Consumo del ejecutable real

El arranque se midió desde `Start-Process` hasta que apareció el título de la ventana. La CPU se expresa como tiempo del proceso dentro de la muestra. Las medidas de reposo, captura y escucha incluyen la interfaz visible. La actividad a distintas frecuencias se midió con la sonda.

| Ejecutable y escenario | Arranque | Muestra | CPU | Residente | Privada | Hilos |
|---|---:|---:|---:|---:|---:|---:|
| v0.1.0 autocontenido, tras abrir | 803 ms | 5 s | 109,4 ms | 160,6 MiB | 119,7 MiB | 16 |
| v0.1.1 autocontenido, tras abrir | 947 ms | 5 s | 2 718,8 ms | 168,5 MiB | 110,2 MiB | 20 |
| v0.1.1 autocontenido, reposo estabilizado | — | 5 s | 1 187,5 ms | 175,2 MiB | 104,9 MiB | 15 |
| v0.1.1 autocontenido, captura | — | 3 s | 1 015,6 ms | 182,7 MiB | 112,3 MiB | 13 |
| v0.1.1 autocontenido, escucha manual | — | 3 s | 1 250,0 ms | 174,9 MiB | 103,9 MiB | 16 |
| v0.1.1 autocontenido, Configuración tras navegar | — | 3 s | 421,9 ms | 186,1 MiB | 122,5 MiB | 16 |
| v0.1.1 ligero, arranque comprobado | 871 ms | — | — | — | — | — |
| v0.1.1 ligero, minimizado en bandeja | — | 5 s | 0,0 ms | 175,6 MiB | 114,6 MiB | 18 |

La traza local identificó actividad de `MS.Internal.Automation.ElementProxy` y del dispatcher relacionada con UI Automation. Se retiraron los desenfoques tras medir, y se mantuvieron los bordes de foco y la accesibilidad. La CPU observada en reposo para v0.1.1 fue superior a la muestra de v0.1.0. Hace falta repetir la comparación bajo la misma carga de escritorio y sin clientes de automatización de diagnóstico. [Muestras adicionales](metricas-v0.1.1.csv)

## Comparación visual

| v0.1.0 | v0.1.1 |
|---|---|
| ![Autoclicker anterior](capturas/01-autoclicker.png) | ![Autoclicker con Electric 2.0](capturas-v0.1.1/01-autoclicker.png) |

- [Configuración](capturas-v0.1.1/02-configuracion.png), [Acerca de](capturas-v0.1.1/03-acerca-de.png), [ventana compacta](capturas-v0.1.1/04-ventana-estrecha.png) y [posición y tiempos avanzados](capturas-v0.1.1/05-posicion-y-tiempos.png).
- [Captura de atajo](capturas-v0.1.1/06-captura-atajo.png) y [captura de ratón](capturas-v0.1.1/07-captura-raton.png) en el ejecutable. Se observó que la espera venció y mantuvo la asignación.
- [Duplicado rechazado](capturas-v0.1.1/08-conflicto.png) y [sesión activa](capturas-v0.1.1/09-activo.png) renderizados desde WPF. Para la captura activa, el motor real usó una salida de prueba sin enviar entradas al escritorio.
- [Escucha manual](capturas-v0.1.1/10-escucha-manual.png), [confirmación](capturas-v0.1.1/11-confirmacion.png) y [escucha automática](capturas-v0.1.1/12-escucha-automatica.png). La sonda verificó el paso a escucha automática y a pausa.
- [125 %](capturas-v0.1.1/dpi-layout-125.png), [150 %](capturas-v0.1.1/dpi-layout-150.png) y [200 %](capturas-v0.1.1/dpi-layout-200.png) son ensayos WPF de la geometría disponible en DIP. Se revisó el escenario del 100 % en el escritorio real. El DPI mixto en monitores físicos sigue pendiente.

## Distribución y pendientes

Ambos ZIP están en `artifacts/v0.1.1/`. El autocontenido pesa **72,38 MiB** e incluye el runtime. El ligero pesa **2,12 MiB** y requiere .NET Desktop Runtime x64 10.0.15 o una revisión posterior de .NET 10. Los dos incluyen los avisos y el ejecutable x64 sin trimming. [Hashes SHA-256](SHA256SUMS-v0.1.1.txt)

Quedan pendientes Windows 10 22H2, alto contraste físico, DPI mixto, botones laterales y captura y parada de emergencia con hardware. El bloqueo, la suspensión y los cambios de pantalla se probaron como mensajes clasificados. El cierre forzado con el cursor confinado requiere validación en un escritorio aislado. Se midió el proceso minimizado después de que su ventana dejó de estar visible. Quedan pendientes la captura del icono, la restauración desde la bandeja y un ensayo prolongado del ejecutable bajo carga.

La sonda Release acepta `--timing "ruta-del-informe.txt"` para la prueba en primer plano y `--visual "directorio-de-capturas"` para las capturas WPF.
