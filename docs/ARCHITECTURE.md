# Arquitectura y dependencias

| Proyecto | Responsabilidad | Referencias internas |
|---|---|---|
| Core | Modelos, contratos, intervalos y conflictos de asignación | Ninguna |
| Engine | Estado, planificación monotónica, cancelación y métricas | Core |
| Windows | Observación física, reserva de emergencia, cursor, `SendInput` y espera cancelable | Core |
| Storage | Identidad embebida y preferencias JSON | Core |
| Desktop | WPF, MVVM, navegación, bandeja, notificaciones y composición | Core, Engine, Windows, Storage |
| Pruebas | Casos unitarios, sonda interactiva y captura WPF | Proyectos evaluados |

El Autoclicker y Multiacción tienen motores separados y comparten los adaptadores nativos y el permiso de emergencia. `SessionController` deja activo un solo motor. QPC proporciona la base temporal. La espera usa un temporizador de alta resolución de Win32 o su respaldo cancelable. La rueda vertical emite un paso discreto. La interfaz consulta métricas hasta cinco veces por segundo, actualiza las propiedades que cambian y suspende las estadísticas al ocultarse.

## Planificación de Multiacción

`MultiActionEngine` reserva las acciones bajo un bloqueo breve y entrega las altas y detenciones a un solo trabajador. `MultiActionSchedule` conserva las configuraciones activas por identificador y ordena sus transiciones en una `PriorityQueue` por vencimiento, tipo de evento y secuencia. En empate, una liberación precede al límite y el límite precede a otra bajada. Cada acción conserva su transición y, cuando corresponde, su vencimiento de límite. Un temporizador y una señal de despertar sirven para todos los vencimientos y comandos de la sesión.

Las bajadas y las subidas se planifican por separado. Un retraso impide recuperar vencimientos mediante ráfagas. Alcanzar el límite, detenerse o fallar libera las entradas adquiridas por la acción. Si llega una bajada física del mismo control, la acción se detiene y la subida física conserva la responsabilidad de liberarlo. Un fallo al liberar desencadena la parada segura e intenta liberar las demás entradas. Windows serializa los eventos enviados y el destino controla cómo los recibe.

Una acción de ratón conserva el turno durante la pulsación y, para clic doble, hasta la segunda liberación. Las demás esperan su turno por orden de llegada. Si el punto de salida corresponde a la propia ventana de ZAREK, la tarjeta espera a que quede disponible y explica el motivo. Si la ventana pasa a cubrir un punto ya confinado, la sesión de puntero que lo detecta se detiene y libera su adquisición. El bloqueo es optativo y requiere la misma posición fija en las acciones de puntero seleccionadas. El máximo es 50 tarjetas y 500 pulsaciones objetivo por segundo, contando dos por clic doble. [Resultados de carga](VALIDATION.md) · [Corrección de ratón y atajos](VALIDATION-0.2.1.md)

La escucha en primer plano usa un observador limitado a los atajos, modificadores y capturas explícitas. El estado transitorio se limpia al retirar el observador. El armado manual y la preferencia de escucha durante toda la sesión de la aplicación amplían temporalmente el alcance. Los atajos configurables de teclado se sondean con `RegisterHotKey` y se liberan después de comprobar conflictos. Los eventos inyectados se excluyen de captura y disparadores. La captura se cancela al perder el foco de la ventana.

`SessionController` coordina la interfaz. `EmergencyMonitor` posee un hook de teclado acotado y el registro de Ctrl + Shift + F10 en un hilo Win32 independiente. Una combinación física cancela el motor desde ese hilo. `EmergencySignal` correlaciona una única notificación del mismo tick con su evento observado. Un evento inyectado puede explicar su propia notificación y jamás renueva el permiso. Una notificación sin correlación provoca una parada de seguridad. El motor también exige un latido de la interfaz durante la ejecución. [LowLevelKeyboardProc](https://learn.microsoft.com/windows/win32/winmsg/lowlevelkeyboardproc) · [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey)

El cursor usa coordenadas del escritorio virtual. El motor cancela al perder supervisión o recibir una notificación de suspensión, bloqueo de sesión, pantalla o distribución de teclado. Para confinar se exige una reserva vigente y un proceso auxiliar vivo. La sesión solo intenta liberar el rectángulo que adquirió. El auxiliar permanece disponible para intentar liberarlo si el propietario termina. La recuperación depende de que el auxiliar siga vivo y tenga acceso al escritorio.

Las preferencias v4 conservan asignaciones y tiempos v3 e incorporan el atajo del selector de posición. La escritura vacía un archivo temporal y lo reemplaza en el mismo directorio. Una sección Multiacción inválida se respalda y descarta de forma independiente cuando el JSON exterior y el Autoclicker son válidos. La importación usa un formato versionado exclusivo para tarjetas y atajos. Los estados de ejecución son transitorios. Una instancia secundaria se rechaza para conservar una sola sesión.

El selector conserva durante diez segundos el permiso explícito para recibir un clic o su atajo de captura fuera de la ventana principal. Cada ventana de la mira usa coordenadas físicas y un estilo que evita activarla. Una notificación de cambio del escritorio, la minimización o Esc cancela la selección. El diagnóstico de Configuración se actualiza a petición y el respaldo mantiene como máximo dos registros locales de 64 KiB.
