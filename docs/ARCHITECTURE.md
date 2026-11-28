# Arquitectura y dependencias

| Proyecto | Responsabilidad | Referencias internas |
|---|---|---|
| Core | Modelos, contratos, intervalos y conflictos de asignación | Ninguna |
| Engine | Estado, planificación monotónica, cancelación y métricas | Core |
| Windows | Observación física, reserva de emergencia, cursor, `SendInput` y espera cancelable | Core |
| Storage | Identidad embebida y preferencias JSON | Core |
| Desktop | WPF, MVVM, navegación, bandeja, notificaciones y composición | Core, Engine, Windows, Storage |
| Pruebas | Casos unitarios, sonda interactiva y captura WPF | Proyectos evaluados |

El motor ejecuta una única sesión. QPC proporciona la base temporal. La espera usa un temporizador de alta resolución de Win32 o su respaldo cancelable. Las acciones de teclado y botón componen bajada y subida. La rueda vertical se representa como dirección discreta y emite un paso, sin retención ni liberación. El motor publica la cadencia objetivo de cada sesión y el promedio de comienzos enviados. La interfaz consulta las métricas hasta cinco veces por segundo durante la ejecución, actualiza propiedades concretas y omite repintados de estadísticas al ocultarse.

La escucha en primer plano usa un observador limitado a los atajos, modificadores y capturas explícitas. El estado transitorio se limpia al retirar el observador. El armado manual y la preferencia de escucha durante toda la sesión de la aplicación amplían temporalmente el alcance. Los atajos configurables de teclado se sondean con `RegisterHotKey` y se liberan después de comprobar conflictos. Los eventos inyectados se excluyen de captura y disparadores. La captura se cancela al perder el foco de la ventana.

`SessionController` coordina la interfaz. `EmergencyMonitor` posee un hook de teclado acotado y el registro de Ctrl + Shift + F10 en un hilo Win32 independiente. Una combinación física cancela el motor desde ese hilo. `EmergencySignal` correlaciona una única notificación del mismo tick con su evento observado. Un evento inyectado puede explicar su propia notificación y jamás renueva el permiso. Una notificación sin correlación provoca una parada de seguridad. El motor también exige un latido de la interfaz durante la ejecución. [LowLevelKeyboardProc](https://learn.microsoft.com/windows/win32/winmsg/lowlevelkeyboardproc) · [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey)

El cursor usa coordenadas del escritorio virtual. El motor cancela al perder supervisión o recibir una notificación de suspensión, bloqueo de sesión, pantalla o distribución de teclado. Para confinar se exige una reserva vigente y un proceso auxiliar vivo. La sesión solo intenta liberar el rectángulo que adquirió. El auxiliar permanece disponible para intentar liberarlo si el propietario termina. La recuperación depende de que el auxiliar siga vivo y tenga acceso al escritorio.

Las preferencias v2 conservan las asignaciones v1 y usan escritura mediante temporal y reemplazo. La escucha permanente de atajos empieza desactivada en perfiles anteriores y nuevos. El modo manual existe en paralelo. La instancia secundaria se rechaza para mantener una sola sesión de automatización.
