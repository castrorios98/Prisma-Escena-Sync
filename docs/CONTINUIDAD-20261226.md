# Continuidad del proyecto — 26 de diciembre de 2026

Aplicación para reproducir simultáneamente video de fondo y subtítulos, con salidas independientes, calibración visual, actos y controles claros para el operador.

Estado: el candidato ES-013 se conserva sin modificación para ensayo en la sala. La prueba sintética de duración no sustituye una presentación real. Antes del uso en un evento, realizar un ensayo integral con los videos, proyectores/pantallas y sonido del lugar; verificar ambas salidas laterales aun si comparten un splitter, calibración de cada señal disponible, transiciones de actos y funcionamiento de Negro/pausa. Preservar el montaje anterior, una copia de seguridad de configuración y una alternativa operativa. Si falta la validación física, no declarar el candidato aprobado para una función.

No recompilar ni alterar el paquete candidato por esta nota. La guía del operador debe comenzar desde extraer el ZIP, con capturas y pasos de asignación, calibración, guardar montaje, selección de actos y control de reproducción. Consultar los documentos e informes anteriores, conservar antecedentes y verificar el artefacto exacto antes de cualquier ensayo. No publicar código, fusionar ni desplegar sin autorización.

## Actualización ES-014 — 26 de diciembre (candidatas locales)

Se reprodujo el defecto de ES-013: al seleccionar otro acto, los archivos directos y los relojes podían seguir apuntando al par anterior. En ES-014 la selección actualiza Fondo y Subtítulos; Reproducir verifica ambos recursos antes de iniciar. Selección, preparación y reproducción quedan diferenciadas. La navegación en vivo no sustituye el par que está reproduciéndose. Se conserva el modo directo, la calibración, el audio y Negro.

- Rama local `codex/es-014`, base `a0e13c8fff481072dff18f34f60c0735a42a31b3`.
- Corrección funcional: `3586397a176c6b6cea63bea7737f433716f836eb`.
- Interfaz Prisma D, solo panel operador: `718da00dd022a8f7ef489b2ab45914edb277f9d0`; gradientes estáticos, sin nuevas dependencias ni animaciones. Informe y guía: `a1870759e0db8f739cad1c886c53dedda3c46eb1`.
- Reportadas 891 comprobaciones aprobadas en cada candidata (datos sintéticos), geometría y cierre correctos. El ensayo contractual de 2730 s quedó incompleto en ambas, código 5, en la primera captura de pantalla del arnés. No se acredita sincronía larga de ES-014 por el PASS histórico de ES-013.
- Se verificaron independientemente las seis huellas SHA-256 de los archivos de entrega y la integridad del bundle Git completo. No se repitieron las pruebas ni se ejecutó el software en esta revisión documental.
- ZIP funcional SHA-256: `2217488f18cd4660f4d85ecd9411e0853f1f4c95614ef2811d102f1f999bbd0f`. ZIP Prisma D SHA-256: `6476390349ff6f8135e6c6d6dcb004754683c19debd9597e324ceaa0daf4be2d`.

**Próximo paso:** repetir el ensayo contractual en escritorio interactivo autorizado, sin cambiar sus criterios, y comprobar la candidata en sala con sus videos, proyectores y audio. Respaldar los ajustes existentes antes de abrir cualquiera de las versiones. No sustituir ES-013; si se requiere regresar, usar su modo directo y verificar ambos nombres antes de reproducir. ES-014 apta únicamente para ensayo, no certificada para función real. Sin publicación de código ni fusión de ramas.

## Publicación autorizada — 26 de diciembre de 2026

Código ES-014 Prisma D publicado como [rama pública codex/es-014](https://github.com/castrorios98/Prisma-Escena-Sync/tree/codex/es-014), commit remoto verificado `9851eea7a42417278edf5b803c81e7713cae1940`. Se cotejaron 22 archivos (código, pruebas y logo) con los blobs de la entrega local `a1870759e0db8f739cad1c886c53dedda3c46eb1`. Base pública ES-004, sin introducir historial local de evidencias, registros, configuraciones ni capturas privadas. La guía e informe públicos son genéricos. No fusionada a main, no versión estable, no ensayo físico ni nueva ejecución. El ZIP portable se entregó de manera privada; no hay Release público del binario. ES-013 permanece intacta.

### Descarga pública — autorización adicional, 26 dic. 16:44 CR

El propietario confirmó que cualquier persona debe poder descargar y usar EscenaSync. Se publicó [ES-014 Prisma D, prepublicación de ensayo](https://github.com/castrorios98/Prisma-Escena-Sync/releases/tag/es-014-preview), etiqueta `es-014-preview`, sobre el commit público `9851eea7a42417278edf5b803c81e7713cae1940`. Archivo `EscenaSync-ES-014-Prisma-D-publico.zip`, 134631 bytes y SHA-256 `0c90effca4767fdcb0962016a4c47a5d10c957d92ca6ec451a456ed54a62c2b9` verificado contra el digest remoto de GitHub. Ejecutable idéntico a la entrega local (SHA-256 `40a15ab4e78e79855fb16c6d3ce0b3b2c2806103159fdada9e82f0418d7f0e96`), documentación genérica sin datos particulares. Descomprimir y abrir EscenaSync.exe. No certificado para una función hasta validar sincronía larga y ensayo físico. Sin fusión a main ni cambios al paquete ES-013.

## Aceptación por equipo operador — 26 de diciembre, 19:24 CR
El propietario comunica que entregó la última versión ES-014, el equipo de la sala la aprobó y tiene previsto utilizarla en su función del 27 de diciembre. Esta es aceptación del equipo operador reportada por el propietario, no una repetición independiente del ensayo contractual de 45:30, cuya evidencia sigue incompleta. La función todavía no ha ocurrido y no se conocen los detalles de cada comprobación física. **Congelar la versión aprobada**: no recompilar ni introducir cambios hasta recibir los resultados del evento. Conservar montaje respaldado y ES-013 en modo directo como alternativa, comprobando ambos archivos y las pantallas/sonido reales antes de comenzar. Después registrar incidencias de la función y decidir correcciones únicamente si hacen falta. La aprobación de una sala no constituye certificación universal de configuraciones ni promoción de la prerelease a versión estable.
