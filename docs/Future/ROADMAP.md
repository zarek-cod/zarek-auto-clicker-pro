# Fases posteriores — no implementar ahora

## Fase 2. Multiacción

Cada acción tendrá identidad estable, entrada normalizada, intervalo, duración, retraso, límite, repetición y posición. El estado y las métricas pertenecerán a cada identificador. La validación de identidad impedirá duplicados antes de registrar disparadores.

Un único planificador monotónico mantendrá una cola por siguiente vencimiento con un desempate estable. Las emisiones se serializarán y cada acción conservará control sobre sus entradas pendientes. El cursor, el temporizador y el adaptador de entrada seguirán compartidos. Se resolverá la competencia por la posición con una política explícita. Los vencimientos atrasados se omitirán sin acumular ráfagas.

La parada global cancelará la cola y liberará todos los recursos adquiridos. La UI seguirá recibiendo métricas por lotes, desglosadas por identificador. La captura, la validación y los adaptadores actuales se reutilizarán antes de introducir persistencia de Multiacción.

Fase 3: Macros con grabación explícita y visible, edición, reproducción, guardado local e importación. No grabar por defecto ni retener datos sensibles.

Fase 4: perfiles avanzados, pulido, empaquetado MSIX, certificación y pruebas Windows 10/11. No afirmar aprobación anticipada de Microsoft Store.
