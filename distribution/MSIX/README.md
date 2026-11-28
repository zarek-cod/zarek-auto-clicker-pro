# Preparación de MSIX

El nombre comercial, la versión en tres componentes, la marca y la cultura se mantienen en `config/product.json`. La futura versión de paquete se obtiene añadiendo `.0` al número de versión de la aplicación.

La identidad del paquete, el nombre distinguido del editor y el certificado deben venir del titular o de la reserva de Microsoft Partner Center. El manifiesto actual de escritorio declara Per-Monitor V2 y se ejecuta con los permisos del usuario. El futuro empaquetado debe conservar ese manifiesto, declarar la aplicación Win32 de escritorio x64 y validar el comportamiento de `SendInput`, los atajos globales y el proceso auxiliar del cursor dentro del paquete.

El logotipo transparente y `app.ico` de `Resources/Assets/Branding` son el origen de los recursos visuales. Antes de empaquetar se deben exportar las imágenes requeridas por el manifiesto de Microsoft Store y comprobarlas en los tamaños y factores de escala del paquete. Los avisos del runtime y los borradores legales están separados. Esta fase entrega los dos portables de Windows x64.
