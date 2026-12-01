# ZAREK ELECTRIC 2.0

| Rol | Color |
|---|---|
| Negro absoluto y fondo principal | `#050507` y `#09090D` |
| Superficie y superficie elevada | `#12121A` y `#1A1A25` |
| Eléctrico, brillante y cian | `#0055FF`, `#2979FF` y `#00F0FF` |
| Violeta, activo y alerta | `#9147FF`, `#00FF94` y `#FF285D` |
| Texto principal y secundario | `#FFFFFF` y `#BFC7DC` |

El agregador WPF `Resources/Themes/Electric.xaml` carga los diccionarios de color, pinceles, tipografía, espacio, radios, iluminación, movimiento, iconos y estilos. Los textos estáticos de interfaz se concentran en `Resources/Localization/es-PE.xaml`. El encabezado usa iluminación radial estática. El foco y la selección se distinguen con color y bordes. Los interruptores y el cambio de módulo usan transformaciones y opacidad de duración breve. **Animaciones** y las preferencias del sistema controlan el movimiento.

La barra lateral mantiene la navegación por módulos y hace visible la ruta activa con una línea eléctrica. Se usan dos columnas a partir de 730 DIP útiles y una columna por debajo. El pie conserva los botones durante el desplazamiento y agrupa estado, modo de escucha, acciones, pulsaciones, tiempo, objetivo, medida y versión. Los avisos de frecuencia usan el objetivo de la sesión mostrada.

La cápsula de captura admite estado de escucha, confirmación, conflicto, cancelación y tiempo agotado. El icono y el borde ayudan a distinguirlos, con detalle textual en los avisos y tooltips. La mira del selector muestra X/Y físicas y desaparece al seleccionar, cancelar o perder el foco.

Multiacción reutiliza `KeyCapture`, `TimeInput`, la mira y las notificaciones. `BindingRow` añade el comando para borrar una asignación. `ActionCard` reúne los ajustes básicos, las métricas y los controles de orden. WPF crea el contenido avanzado cuando se expande la tarjeta. El panel alinea tarjetas por filas y conserva el acceso a las acciones de la barra inferior durante el desplazamiento. El encabezado muestra la cadencia objetivo de todas las tarjetas habilitadas y la barra inferior indica las configuradas, habilitadas y activas.

La marca deriva del PNG original, con una variante transparente de placa negra y un ICO de resoluciones 16–256. La tipografía usa Segoe UI Variable con Segoe UI como alternativa. La aplicación declara Per-Monitor V2 y usa colores del sistema en alto contraste.
