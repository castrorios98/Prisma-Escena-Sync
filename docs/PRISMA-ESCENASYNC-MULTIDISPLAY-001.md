# PRISMA-ESCENASYNC-MULTIDISPLAY-001 · Auditoría y arquitectura multipantalla

1 de enero de 2027. **Investigado y diseñado. Nada implementado, nada probado en 8 pantallas.** Sustituye al
borrador del 31 de diciembre de 2026 e incorpora las decisiones posteriores y la investigación de equipo.

## 1. Resumen

- EscenaSync es hoy un reproductor de **dos videos** con **tres salidas fijas**. Ocho pantallas no salen de cambiar un
  número: el «tres» está en el motor, la calibración, el perfil guardado y la interfaz.
- Dos comportamientos contradicen lo pedido: **un fallo cierra todas las salidas** y **los subtítulos son video**.
- Duplicar un contenido en varias ventanas no añade decodificación. Lo caro es cada video **distinto**.
- Ocho salidas físicas son ante todo una decisión de **hardware**: una tarjeta de consumo actual no las ofrece.

## 2. Decisiones aprobadas

Hasta 8 pantallas físicas como capacidad inicial, ampliable; hasta 8 contenidos independientes (según el equipo);
duplicación configurable; grupos de salidas; calibración individual; perfiles de distribución; imágenes y fondos;
videos complementarios; varios idiomas. **Segundo idioma: subtítulos independientes de texto por defecto, con otro
MP4 como opción.**

## 3. Estado real del código

Base: rama `es-015-final` (`a5e026c`), C#/WPF sobre .NET Framework 4, compilado con el `csc` de Windows.
ES-014 (`es-014-final`) es la versión que funcionó en el evento de San José según su responsable; ES-015 cambia
sobre todo la apariencia y no se ha probado con proyectores. Una copia de ES-015 compila (auditoría del 31-12). No
se ejecutó la aplicación ni las pruebas `docs/ES-0xxTests.cs`. Las líneas citadas se comprobaron en `a5e026c`.

| Área | Cómo funciona hoy | Referencia |
|---|---|---|
| Reproducción | Dos `MediaPlayer`; las salidas 2 y 3 muestran el mismo dibujo | `EscenaSync.cs:671` |
| Sincronía | El fondo manda (con audio); los subtítulos se corrigen con `SpeedRatio` | `EscenaSync.cs:820-843` |
| Detección | `Screen.AllScreens` + firma de posición, tamaño e identidad; `DisplaySettingsChanged` | `EscenaSync.cs:441-489` |
| Identidad | Asignación por `\\.\DISPLAYn`; `MonitorKey` para confirmar calibraciones | `Installation.cs:116`, `EscenaSync.cs:613` |
| Calibración | Posición y escala por salida, 3 fijas | `Installation.cs:43,48,95` |
| Fallos | `Fail` → `Reset`, que cierra las salidas | `UI.cs:290`, `EscenaSync.cs:861` |
| Perfil | Un solo `montaje.xml`, escritura con respaldo | `EscenaSync.cs:295` |

Hallazgos que condicionan el diseño:

1. Un perfil que no tenga exactamente 3 salidas se rechaza. El formato nuevo necesita **otro nombre de archivo** para
   que ES-015 siga leyendo el suyo.
2. Cualquier cambio de topología, incluso de una pantalla sin usar, invalida el montaje.
3. La identidad guardada puede renumerarse; dos proyectores iguales pueden ser indistinguibles.
4. No se lee frecuencia, orientación, conector ni tarjeta.
5. Solo MP4: sin imágenes ni texto.
6. La pantalla del operador queda reservada: 8 salidas exigen **9 pantallas**.

## 4. Matriz de funcionalidades

| Requisito | Estado | Detalle |
|---|---|---|
| Fondo y subtítulos sincronizados | Existe | Reloj seguidor con corrección |
| Duplicar subtítulos en software | Parcial | Solo «Lateral 2» |
| Duplicar el fondo u otro contenido | Falta | |
| Grupos de salidas | Falta | |
| Duplicación por splitter | Existe | Una calibración conjunta |
| Declarar un splitter o matriz | Falta | El software no lo sabe |
| Más de 3 salidas / más de 2 contenidos | Falta | |
| Subtítulos de texto, varios idiomas | Falta | |
| Imagen o fondo fijo | Falta | |
| Identificar pantallas | Existe | Número en cada una |
| Identidad estable y reconexión | Parcial / falta | Reasignación manual |
| Aislar el fallo de una pantalla | Falta | Hoy detiene todo |
| Calibración: posición, escala | Existe | |
| Márgenes, recorte, rotación | Falta | |
| Varios perfiles de distribución | Falta | Uno solo |
| Mapa visual de pantallas | Falta | Listas desplegables |
| Comprobación previa de capacidad | Falta | Solo archivos y asignación |
| Lista de actos | Existe | Cada acto es un par de videos |

## 5. Arquitectura propuesta

- **Pantalla física**: identidad por `QueryDisplayConfig` (ruta del monitor y conector), resolución, Hz, posición,
  orientación. Ante ambigüedad confirma el operador; nunca se adivina.
- **Salida lógica** (canal): nombre, tipo (video, imagen, texto), un archivo por acto e idioma, si lleva el audio.
  Sin máximo en el modelo; 8 en la interfaz inicial.
- **Grupo**: conjunto con nombre de salidas lógicas para actuar juntas (negro, mostrar, identificar).
- **Duplicación**: una salida lógica asignada a varias pantallas.
- **Reparto externo declarado**: «esta salida alimenta N pantallas por splitter/matriz». Solo informa y advierte que
  la calibración es conjunta.
- **Calibración por pantalla**, no por canal.

Motor: un reloj maestro (el canal con audio) y un seguidor por cada **video distinto**; un `MediaPlayer` por archivo
distinto, nunca por pantalla. Imágenes y texto no consumen decodificador. El texto (`.srt`, UTF-8) sigue el reloj
maestro y puede ocupar pantalla propia o superponerse a un video.

```
 ARCHIVOS              SALIDAS LÓGICAS              PANTALLAS
 fondo.mp4  ─► [1 Fondo + audio] (maestro) ──┬──► P1
                                             └──► P7  (copia por software)
 es.srt     ─► [2 Subtítulos ES] ────────────┬──► P2 ──splitter──► 2 proyectores (declarado)
                                             └──► P8
 en.srt     ─► [3 Subtítulos EN] ───────────────► P3
 ko.mp4     ─► [4 Subtítulos KO en video] ──────► P4
 extra.mp4  ─► [5 Complementario] ──────────────► P5
 hola.png   ─► [6 Bienvenida] ──────────────────► P6
 Grupo «Laterales» = salidas 2, 3 y 4
```

```
 reloj maestro ──┬─► seguidor por video distinto (corrige deriva)
                 ├─► pista de texto (elige la línea por tiempo)
                 └─► imágenes (sin reloj)
```

### Fallos y reconexión

| Suceso | Comportamiento |
|---|---|
| Se desconecta una pantalla | Se oculta esa ventana (que Windows no la mueva a la del operador); el resto sigue |
| Vuelve la misma pantalla | Aviso; un clic la restituye. Automático solo si se activa |
| Identidad dudosa al volver | No se asigna sin confirmación |
| Falla un video seguidor | Ese canal a negro |
| Falla el maestro o el audio | Pausa y negro general, como hoy |
| Cae el controlador gráfico | Todo se detiene; no se promete continuidad |

### Perfiles

`montajes\<nombre>.xml`, versión 2: pantallas, salidas, grupos, reparto declarado, calibraciones. `montaje.xml` se
**importa sin modificarlo**. Un perfil dañado o de versión desconocida nunca se sobrescribe.

## 6. Panel del operador

Tres pasos: **Conectar, Repartir, Comprobar**.

```
 MONTAJE [San José ▾] [Guardar] [Guardar como]
 ┌ Pantallas (como en Windows) ─────────────────┐ ┌ Contenidos ──────┐
 │ [Operador] [1 Fondo ●] [2 ES ●×2] [3 EN ●]   │ │ ● Fondo (audio)  │
 │            [4 KO ●] [5 Video ●] [6 Imagen ●] │ │ ● Subtítulos ES  │
 │            [7 Fondo ⧉] [8 ES ⧉]              │ │ ● Subtítulos EN  │
 │ [Identificar] [Volver a detectar]            │ │ [+ Contenido]    │
 └──────────────────────────────────────────────┘ └──────────────────┘
 Grupos: [Laterales ▾]  [Negro grupo] [Mostrar grupo]
 COMPROBACIÓN ✔ 8/8 pantallas ✔ archivos ⚠ 4 videos distintos: hacer ensayo
 [Ensayo en ventanas]                       [Preparar salidas]
```

Reglas: nombres además de números; estado con texto e icono, no solo color; alternativa sin arrastre; en función no
se puede reasignar; «Negro general» siempre visible.

## 7. Hardware: qué pone el software y qué no

| Vía | Windows ve | Salida independiente | Nota |
|---|---|---|---|
| Salidas de la tarjeta (HDMI/DisplayPort) | Una por conector | Sí | Límite de la tarjeta |
| Hub DisplayPort MST | Varias | Sí | **No sube** el máximo de la tarjeta; comparte ancho de banda |
| Splitter HDMI | Una | No | Copia idéntica |
| Matriz HDMI | Sus entradas | Solo tantas como entradas usadas | El reparto ocurre fuera; vigilar EDID |
| Adaptador USB (DisplayLink) | Varias | Sí | Usa CPU, GPU y USB; riesgo con video a pantalla completa |
| Controlador de videowall (p. ej. Datapath Fx4) | Según su modo | Trocea una imagen | No es un multiplicador de contenidos independientes sin diseño de lienzo |
| Tarjeta profesional multisalida | 8 | Sí | Vía más directa para 8 |

Cifras de fabricante (consultadas el 1-01-2027; confirmar el modelo concreto antes de comprar):

- GeForce series 30, 40 y 50: **hasta 4 monitores** por tarjeta
  ([comparador NVIDIA](https://www.nvidia.com/en-us/geforce/graphics-cards/compare/)). Con 8+1 pantallas no basta
  una.
- Matrox LUMA Pro A380 Octal: **8 salidas Mini DisplayPort** en una tarjeta de una ranura
  ([ficha](https://video.matrox.com/en/products/video-walls/luma-pro-series/a380-octal-tech-specs)). La novena
  (operador) saldría de otra salida gráfica; la convivencia hay que probarla.
- DisplayLink en Windows: el vendedor recomienda **hasta 8 a 1080p** (4 a 4K), sin garantía, consumiendo CPU y GPU
  ([Plugable](https://kb.plugable.com/question/2847179)).
- MST: el número máximo lo fija la tarjeta, no el concentrador
  ([StarTech](https://www.startech.com/en-de/faq/mst-hubs-video-card-display-limitation)).

Opciones para el montaje, de menor a mayor coste y riesgo técnico:
A) 4 salidas independientes (una tarjeta, operador incluido en la gráfica integrada si la placa lo permite) más
splitters para las copias. B) Dos tarjetas. C) Tarjeta profesional de 8. No se recomienda basar una función en
adaptadores USB sin un ensayo largo. **No se ha probado ninguna de las tres.**

### Requisitos mínimos propuestos (a validar)

Una salida física por pantalla independiente más la del operador; video H.264 1080p30 con decodificación por
hardware; 8 GB de RAM (16 GB por encima de 4 videos distintos); archivos en SSD local; HDMI/DP activos y
certificados; tendidos largos con extensores, no cable pasivo.

## 8. Evaluación de rendimiento

Medido en una PC de escritorio (CPU de 6 núcleos, GPU de gama de entrada con 4 GB, **un solo monitor** 1080p60), clip
sintético H.264 1080p30 8 Mb/s, 20 s por caso.

| Videos/ventanas | Decod. GPU | 3D | VRAM MB | RAM MB | CPU | Dispersión |
|---|---|---|---|---|---|---|
| 1/1 | 15 % | 9 % | 106 | 223 | 0,4 % | 0 ms |
| 2/3 (hoy) | 31 % | 20 % | 560 | 370 | 0,6 % | 19 ms |
| 2/8 | 24 % | 33 % | 251 | 377 | 1,2 % | 2 ms |
| 4/4 | 52 % | 28 % | 586 | 669 | 1,1 % | 57 ms |
| 6/6 | 66 % | 35 % | 643 | 965 | 1,9 % | 23 ms |
| 8/8 | 72 % | 37 % | 994 | 1255 | 2,2 % | 30 ms |
| 9/9 | 59 % | 29 % | 827 | 1404 | 2,4 % | 102 ms |

**No demuestra** comportamiento con 8 salidas reales (las ventanas eran de 640×360), ni cuadros perdidos, 4K, 60 fps
o una hora continua; los contadores de GPU son pocas muestras. Sí indica que la CPU no limita, que cada video
distinto cuesta unos 150 MB de RAM y que sin corrección los relojes se separan hasta 100 ms. Límite inicial sin
aviso: **4 videos distintos 1080p30**; por encima, ensayo de 60 s en el equipo real antes de permitir la función.

## 9. Pruebas de aceptación

S = simulada con ventanas (sin valor físico). F = exige pantallas reales.

| Prueba | S | F | Criterio |
|---|---|---|---|
| 1, 2, 4, 8 salidas independientes | ✔ | ✔ | Cada una su contenido; deriva < 40 ms |
| Copias y grupos | ✔ | ✔ | Un reproductor por archivo; negro de grupo no afecta a otros |
| Texto en dos idiomas | ✔ | ✔ | Cambio de línea a ±100 ms durante 45:30; pausa y salto correctos |
| MP4 como segundo idioma | ✔ | ✔ | Igual que un video seguidor |
| Splitter declarado | — | ✔ | Aviso de calibración conjunta |
| Desconexión en función | ✔ | ✔ | Las demás no parpadean; nada salta al operador |
| Reconexión y cambio de puerto | — | ✔ | Nunca se asigna mal sin confirmar |
| Reinicio y perfiles | ✔ | ✔ | Misma asignación y calibración |
| Resoluciones, Hz y DPI distintos | — | ✔ | Encuadre correcto |
| Saturación | ✔ | ✔ | Avisa antes; degrada un seguidor, no el maestro |
| Perfil dañado o antiguo | ✔ | — | No se sobrescribe; ES-015 sigue leyendo el suyo |
| Función completa 45:30 | — | ✔ | Sin cortes ni deriva |

## 10. Riesgos

- Romper la sincronía que ya funcionó en sala: conservar ES-014 y ES-015 sin tocarlas.
- `MediaPlayer` de WPF no informa cuadros presentados: la posición del reloj no prueba sincronía visual; medir con
  cámara.
- Todas las ventanas comparten proceso: un fallo gráfico las detiene todas.
- Identidad ambigua con equipos idénticos, matrices o adaptadores.
- Con dos tarjetas puede haber copia entre ellas y pérdida de fluidez: no medido.
- HDCP: contenido protegido puede verse en negro según el camino de señal.
- Copias por software en pantallas de distinta frecuencia no muestran el mismo instante exacto.

## 11. Plan por fases

| Fase | Contenido | Se acepta cuando |
|---|---|---|
| 0 | Elegir equipo y medirlo con salidas reales | Hay cifras de ese equipo |
| 1 | «3 fijas» → listas, mismo comportamiento | ES-007 a ES-014 igual; ensayo 45:30 |
| 2 | Identidad de pantalla y fallo aislado | Desconectar una no detiene las demás |
| 3 | N salidas, copias, grupos, perfiles v2 | 8 ventanas simuladas; ES-015 lee lo suyo |
| 4 | N videos distintos e imágenes | Deriva < 40 ms en 45 min con 4 videos |
| 5 | Subtítulos de texto e idiomas | Criterio ±100 ms |
| 6 | Panel de reparto | Una persona no técnica monta 4 pantallas sin ayuda |
| 7 | Validación física | 8 salidas reales, función completa |

Cada fase en su rama, sin tocar `main` ni las de entrega. La fase 1 es la de mayor riesgo.

## 12. Lo que falta decidir o comprobar

1. Equipo de destino y presupuesto (opciones A, B o C), y si hay hardware prestado para la fase 0.
2. Cuántos videos **distintos** a la vez se usarán de verdad en la sala.
3. Autorización para empezar la fase 1.

Estado: investigado y diseñado. No implementado, no probado, sin revisión independiente.
