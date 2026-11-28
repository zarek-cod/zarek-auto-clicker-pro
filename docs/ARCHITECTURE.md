# Arquitectura y dependencias

| Proyecto | Responsabilidad | Referencias internas |
|---|---|---|
| Core | Modelos, contratos, intervalos y conflictos de asignación | Ninguna |
| Engine | Estado, planificación monotónica, cancelación y métricas | Core |
| Windows | Selección física, registro de atajos, cursor, `SendInput` y espera cancelable | Core |
| Storage | Producto embebido y preferencias JSON versionadas | Core |
| Desktop | WPF, MVVM, navegación, bandeja, notificaciones y composición | Core, Engine, Windows, Storage |
| Pruebas | Casos unitarios y sonda interactiva con ventana local | Proyectos evaluados |

El motor ejecuta una sesión por vez. Espera con QPC mediante `Stopwatch` y un temporizador de espera de alta resolución cuando Windows lo permite. Usa el temporizador convencional o una espera cancelable como respaldo. Los plazos conservan una cadencia monotónica y se ajustan si el sistema se retrasa. La interfaz consulta métricas como máximo cinco veces por segundo durante la sesión.

La captura comparte un observador de bajo nivel y descarta las entradas inyectadas antes de decidir una asignación o disparador. El estado transitorio se limpia al retirar el observador. Los atajos se escuchan con la ventana activa, durante el armado explícito y durante la automatización. Los atajos configurables de teclado se comprueban con `RegisterHotKey` al asignarlos y al armar o comenzar. El registro de prueba se libera para que otras ventanas sigan recibiendo sus teclas. Los botones de ratón se observan de forma no exclusiva. La parada de emergencia conserva su registro durante el armado y la sesión, y el observador identifica la combinación física.

El motor cancela al perder la supervisión o cuando la aplicación detecta un bloqueo de sesión, suspensión, cambio de pantalla o de distribución de teclado. Si había iniciado una pulsación, intenta terminarla. La posición fija usa coordenadas del escritorio virtual. Para confinar el cursor, la sesión verifica la emergencia y espera a que un proceso auxiliar local esté listo. El auxiliar vigila la terminación y solo intenta liberar el rectángulo adquirido. Se inicia únicamente cuando se pide bloqueo.

Las preferencias válidas se escriben mediante un archivo temporal y un reemplazo en el mismo directorio. Los datos ilegibles de formato inválido se apartan para recuperación. La instancia secundaria se rechaza para evitar dos sesiones de automatización en el mismo escritorio.
