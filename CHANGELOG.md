# Cambios

## 0.2.2 · Corrección de entradas y diagnóstico

- Seguir el cursor, moverlo a un punto fijo y confinarlo usan operaciones separadas. La posición fija respeta la región permitida por Windows.
- La mira conserva la selección al cambiar el foco y acepta el clic o un atajo configurable. Intro es el valor inicial y Esc cancela.
- Las comprobaciones de atajos distinguen asignaciones internas de reservas de Windows, liberan los registros temporales y validan la entrada que cambió.
- Las tarjetas muestran el límite de tiempo efectivo y permiten quitarlo. Se añadió un diagnóstico copiable y un registro local de errores de tamaño limitado.

## 0.2.1 · Correcciones de Multiacción

- Las tarjetas de puntero esperan si el destino está sobre ZAREK. El botón Iniciar queda disponible antes de las opciones de posición. Las tarjetas de ratón en espera reciben el cursor por orden de llegada.
- Los atajos de función funcionan mientras un campo editable tiene el foco. La escucha se puede habilitar aunque otro atajo esté ocupado y muestra la causa al rechazar un inicio.
- Clic simple, doble, posición fija, mira y bloqueo se muestran en la tarjeta cuando corresponden. Teclado y rueda presentan sus propios controles.
- Mensajes específicos para conflictos físicos, tiempos incompatibles, atajos ocupados y espera del cursor. Se conservan los límites de 5 ms, 1 ms y 500 pulsaciones objetivo por segundo.

## 0.2.0 · Multiacción

- Hasta 50 tarjetas con tiempos, repetición, entradas, posiciones y atajos independientes. Captura física directa y rechazo de duplicados incluso en tarjetas deshabilitadas.
- Planificador monotónico compartido para las acciones de Multiacción. Las pulsaciones se pueden solapar y las acciones de ratón coordinan el cursor.
- Inicio y detención por tarjeta, parada de emergencia común y cesión de la entrada al detectar el mismo control físico. Autoclicker y Multiacción tienen ejecución mutuamente excluyente.
- Preferencias v3 compatibles con la v0.1.1, recuperación parcial de Multiacción y exportación e importación JSON.
- Tarjetas adaptables con opciones avanzadas plegables, métricas agrupadas, pruebas del planificador y dos ediciones portables.

## 0.1.1 · ZAREK ELECTRIC 2.0

- Nuevo encabezado, navegación, estadísticas, avisos y confirmaciones. Variante transparente del logo original e icono multirresolución.
- Captura de rueda vertical, estados por cápsula y escucha de atajos optativa mientras la aplicación siga abierta.
- Reserva de emergencia en hilo independiente, correlación de eventos inyectados, seguimiento del supervisor del cursor y respuestas a cambios de sesión.
- Preferencias v2 compatibles con las asignaciones anteriores. Menos notificaciones de interfaz durante el motor activo.
- Portable autocontenido y portable ligero. CI de Windows y sondas locales separadas.
- Mínimo operativo de 5 ms ratificado mediante ocho ensayos locales.

## 0.1.0

Primera versión preliminar del autoclicker individual para Windows x64.
