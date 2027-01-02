# Prisma EscenaSync

**[Descargar EscenaSync ES-014 para Windows (ZIP portable)](https://github.com/castrorios98/Prisma-Escena-Sync/releases/tag/es-014)**. Descomprima y abra `EscenaSync.exe`. Funcionó en el evento de San José del 27 de diciembre según su responsable; sin certificación independiente y sin la prueba de 45:30 completada en esta versión.

**[Auditoría y arquitectura multipantalla (1-01-2027)](docs/PRISMA-ESCENASYNC-MULTIDISPLAY-001.md):** diseño para revisión; no implementado.

**[Punto de reanudación — 26 de diciembre de 2026](docs/CONTINUIDAD-20261226.md)**: consultar primero para continuar el trabajo y preservar entregas anteriores.

Reproductor de dos vídeos sincronizados para Windows: fondo central y subtítulos laterales, con un panel de operación y hasta tres salidas externas. Un splitter puede duplicar los subtítulos en dos pantallas físicas; esa señal compartida solo admite una calibración digital conjunta. Las salidas independientes permiten calibraciones distintas.

## Estado al 26 de diciembre de 2026

- ES-006 a ES-009C: candidatos locales de validación, calibración, reemplazo de actos, protección de configuraciones de prueba y lectura de metadatos reales. Se conservaron las evidencias de fallos anteriores.
- ES-010C: ensayo contractual breve de 25 segundos con clips sintéticos aprobado en evidencia (código 0, 11 filas de datos y 32 capturas). Se comprobaron sincronización, saltos, Negro y cierre de los procesos propios. No acredita el final natural del vídeo, una función de 45:30 ni proyectores físicos.
- Ajustes de salida posteriores: ventana limpia y sin controles para el público, encaje en pantalla asignada y movimiento/redimensionamiento solo durante preparación; preflight de ensayo correcto. Falta verificar físicamente diferentes pantallas, DPI y configuraciones.
- ES-011: candidata histórica con lista de actos, **no utilizar en presentaciones**. ES-012 es la candidata local posterior con identidad estable de actos, duplicación y regresiones nuevas de preparación, reordenamiento, recuperación y persistencia. No cuenta con ensayo contractual actualizado ni prueba física, y todavía no está certificada para presentaciones.

- ES-013: candidata portable local. El ensayo breve histórico pasó; tras un fallo de sincronización en la primera corrida larga se corrigió el seguimiento de los dos vídeos. La prueba sintética de 45:30 posterior pasó, según los registros cotejados. **Candidata para ensayo controlado, NO-GO para función real** hasta verificar físicamente los actos completos, las pantallas y el audio. Conservar el sistema anterior y sus ajustes como respaldo. El código candidato no se ha publicado.

- ES-014: [rama pública de ensayo Prisma D](https://github.com/castrorios98/Prisma-Escena-Sync/tree/codex/es-014); dos paquetes locales (corrección funcional y Prisma D). La selección de actos actualiza Fondo y Subtítulos; Reproducir verifica el par seleccionado. 891 comprobaciones reportadas por candidata, seis huellas de entrega y bundle verificados. El ensayo largo quedó incompleto por un fallo de captura del arnés; aceptada por el equipo operador según informe del propietario del 26 de diciembre a las 19:24 CR, con uso previsto el día 27. Pendiente resultado del evento y ensayo contractual independiente; no certificada universalmente. Conservar ES-013 como respaldo en modo directo.

## Experiencia aprobada

1. Identificar pantallas y asignar fondo y subtítulos; conservar pantalla del operador.
2. Cargar pares de vídeo de los actos por adelantado; ver cuál está preparado, en reproducción o siguiente.
3. Calibrar con guías de encuadre, cruz central y escala; guardar perfiles independientes por salida lógica.
4. Presentar solamente el vídeo, sin bordes, barras de tiempo ni controles. Encajar la salida física en la pantalla completa seleccionada; permitir ajustes en preparación y bloquear movimientos accidentales durante la función.
5. Pausar, reanudar y saltar ambos vídeos juntos; preparar el siguiente acto manualmente, sin reproducción automática ni pérdida de calibración. Negro conserva prioridad; un solo audio activo.

## Próxima validación

ES-014 se usó el 27 de diciembre en San José y funcionó correctamente según informa el propietario. La versión final descargable añade el icono; su fuente está en la rama `es-014-final`. Proteger los ajustes, comprobar salidas y sonido reales y conservar ES-013 como respaldo en modo directo. El ensayo contractual largo independiente permanece pendiente. No promover la publicación de ensayo a una versión estable sin la evidencia correspondiente.
