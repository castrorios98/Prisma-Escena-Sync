# ES-015: diseño actualizado

Base: ES-014 (b3f1d0a15da485bdad5ae44c7b8479e42b0c0795). Cambia solo el color y la etiqueta de versión. Sustituye al estándar Prisma D por la paleta familiar inspirada en Discord.

## Capturas

Ventana real en modo ensayo, con videos sintéticos y sin proyectores.

![01-PREPARACION](capturas-ES-015/01-PREPARACION.png)

![01-ANEXO-PANTALLAS-Y-CALIBRACION](capturas-ES-015/01-ANEXO-PANTALLAS-Y-CALIBRACION.png)

![02-OPERACION-REPRODUCIENDO](capturas-ES-015/02-OPERACION-REPRODUCIENDO.png)

![03-OPERACION-PAUSADA-NEGRO](capturas-ES-015/03-OPERACION-PAUSADA-NEGRO.png)

![04-OPERACION-PREPARADO](capturas-ES-015/04-OPERACION-PREPARADO.png)

![05-OPERACION-ERROR](capturas-ES-015/05-OPERACION-ERROR.png)

## Colores y contraste medido

| Uso | Color | Contraste |
|---|---|---|
| Lienzo / superficie / elevada | #1E1F22 / #2B2D31 / #313338 | - |
| Texto principal | #F2F3F5 | 9,03 a 14,84 |
| Texto secundario | #B5BAC1 | 5,07 a 8,44 |
| Atenuado (se aclaró: #949BA4 bajaba a 3,5) | #ADB3BB | 4,75 o más |
| Botón principal (texto blanco) | #4752C4 | 6,42; al pasar el cursor 5,95 |
| Acento de bordes y progreso (#5865F2 daba 2,99) | #7983F5 | 3,05 a 5,01 |
| Verde / ámbar / rojo de texto | #4FCB86 / #F0B232 / #FF9A9C | 4,81 o más |
| Borde de control | #80848E | 3,04 o más sobre superficies; 2,64 sobre ámbar suave y 2,68 sobre hover |

Los controles desactivados se ven atenuados y no se midieron.

## Pruebas sobre este código

| Prueba | Resultado |
|---|---|
| Validación | 636 |
| ES-007 | 83 |
| ES-008 | 35; **intermitente**: falló 2 de 4 veces («Falló el video de fondos» tras la comprobación 32), igual que el código de ES-014 (2 de 4) |
| ES-009 | 72 |
| ES-012 | 37 |
| ES-013 | 13 |
| ES-014 | 15 |

No se repitieron la geometría del ejecutable ni el ensayo contractual de 2730 s. En ES-007Tests solo se renombró un color.

## Detalles heredados de ES-014, sin corregir

«Oculta sin pausar» se corta; la franja de estado muestra siempre el icono de reproducir, también en error; el óvalo de estado se ve irregular; subtítulos muy pequeños.
