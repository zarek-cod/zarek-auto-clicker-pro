# ZAREK ELECTRIC

La fase 1 usa negro profundo `#09090B`, grafito `#15151B` y superficie elevada `#1C1C24`. Los acentos son azul eléctrico `#246BFF`, cian `#00E5FF` y violeta `#8B5CFF`. El estado activo usa verde `#25F29C` y el error rojo `#FF4D72`. Los textos principal y secundario usan `#F8FAFF` y `#B8C0D4`.

- El agregador `Resources/Themes/Electric.xaml` carga color, pinceles, tipografía, espaciado, radios, iluminación, movimiento y estilos por familia. Los textos estáticos se concentran en `Resources/Localization/es-PE.xaml`. Los iconos son geometrías XAML propias.
- La barra lateral muestra el logotipo aportado y el acceso a la parada de emergencia. Si falta el recurso de marca se muestra ZAREK. El nombre, la versión y la familia de fuente vienen de `config/product.json`. La interfaz solicita Segoe UI Variable con Segoe UI como alternativa del sistema.
- El panel usa dos columnas a partir de 730 DIP de ancho útil. Debajo de ese umbral apila las secciones. La barra de estado conserva los controles de inicio y detención al desplazarse. El manifiesto declara Per-Monitor V2.
- La iluminación del encabezado es estática. Los botones usan una transición breve de opacidad al interactuar. La preferencia **Animaciones** y la configuración del sistema permiten desactivarla. Los pinceles de alto contraste se resuelven con colores del sistema.
- La cápsula reutilizable presenta la asignación y un icono para teclado o ratón. Durante la escucha indica qué hacer y marca el borde en cian. Una captura cancelada, vencida o rechazada conserva la asignación previa. El servicio se comparte entre cápsulas y selector de coordenadas.
