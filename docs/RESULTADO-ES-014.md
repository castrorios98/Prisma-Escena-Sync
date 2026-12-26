# ES-014 · Informe local del 26 de diciembre de 2026

**Candidatas para ensayo. Pendiente de validación contractual y física.** Sin publicación, fusión ni reemplazo de ES-013.

Base de código 82acd336946836a32f3fcb593fd4b9baca01775d. HEAD aislado a0e13c8fff481072dff18f34f60c0735a42a31b3 solo añade documentación respecto de esa base. Rama local codex/es-014.

- 3586397a176c6b6cea63bea7737f433716f836eb · Funcional. La selección se guarda por identidad, separada del preparado. El clic comprueba ambos recursos y las fuentes de los dos relojes. Si cambia el par, reutiliza la transición existente y solo arranca tras confirmar la carga del destino. Al navegar en vivo siguen los relojes anteriores. La recuperación usa el par preparado. Se mantiene la entrada directa.
- 718da00dd022a8f7ef489b2ab45914edb277f9d0 · Prisma D. Solo Theme y UI. Pizarra #131923, superficie #182332, hielo #9CD8F1 a lavanda #BBB5F4, gradientes estáticos y filas con selección persistente. Mismo recurso de logo. Sin dependencias, desenfoques ni animaciones nuevas.

## Defecto y corrección

El registro y la captura de antes muestran la selección B y los campos y relojes A/AS con running=True sobre ES-013. Se usaron cuatro clips sintéticos de 12 segundos a 30 fps, marcados A rojo, AS amarillo, B azul y BS verde. En ambas candidatas se verificaron los nombres visibles y las rutas de los dos MediaClock. Las capturas de las salidas permiten reconocer los marcadores.

| Prueba | Funcional | Prisma D |
|---|---:|---:|
| Validación | 636 | 636 |
| ES-007 | 83 | 83 |
| ES-008 | 35 | 35 |
| ES-009 | 72 | 72 |
| ES-012 | 37 | 37 |
| ES-013 | 13 | 13 |
| ES-014 | 15 | 15 |
| Geometría y cierre del ejecutable portable | pasa | pasa |
| Ensayo contractual de 2730 s | incompleto, salida 5 | incompleto, salida 5 |

Las suites se ejecutaron con perfiles de prueba y clips ficticios. ES-014 incluye A → B → A, navegación en vivo, pausa, selección tras reordenar, bloqueo de archivo ausente y corrupto, Negro, audio, salidas, calibración, reconstrucción del panel desde XML guardado y modo directo. El reinicio de la prueba ES-014 crea una nueva instancia del panel dentro del proceso. ES-013 indujo desfase y comprobó su reducción. En las dos candidatas el arnés de geometría verificó las mismas cuatro áreas a 96 dpi en 1920 × 1080.

## Bloqueo de la prueba larga

Windows no permitió ejecutar el lanzador .ps1 en esta sesión. Se compilaron el arnés contractual original y la aplicación con csc y se ejecutó Harness.exe en modo long con duration_s=2730, los MP4 sintéticos largos de ES-013 abiertos en lectura y las herramientas FFmpeg locales. En ambas se superó la verificación inicial de clips y se inició la aplicación. El arnés salió con código 5 al intentar la primera captura. Una copia de diagnóstico que amplía el mensaje de error confirmó Graphics.CopyFromScreen en Harness.Sample, con «Controlador no válido». No se sustituyó la medición por capturas internas ni se acreditó la duración restante. El cierre de las aplicaciones dio código 0.

Para repetir, en una sesión de escritorio interactiva con una sola pantalla libre y sin proyectores, use la revisión correspondiente del bundle y ejecute desde su raíz el lanzador original con PowerShell 7 y rutas locales absolutas. Reserve la pantalla durante todo el ensayo.

    pwsh -NoProfile -File .\docs\ES-003\ensayo-45min.ps1 -Ffmpeg "C:\ruta\ffmpeg.exe" -Ffprobe "C:\ruta\ffprobe.exe"

Exigir final natural, marcas válidas, diferencia máxima de un cuadro y código 0. Después seguir la guía de sala. El resultado anterior de ES-013 no certifica ES-014.
