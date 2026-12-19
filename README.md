# Escritorio DM

Un escritorio minimalista para Windows: barra superior, dock, inicio a pantalla completa, explorador de archivos, calendario y widgets, todo con el mismo estilo de vidrio.

![Escritorio](capturas/escritorio.jpg)

> Versión de prueba. Los comentarios y reportes son bienvenidos en **Issues**.

## Descargar

1. Baja el `.zip` más reciente desde **Releases**.
2. Descomprímelo (no lo abras desde dentro del zip) y ejecuta `EscritorioDM.exe`.
3. Si aparece "Windows protegió su PC", es porque el programa no está firmado: *Más información > Ejecutar de todas formas*.

No se instala nada ni pide permisos de administrador.

**Requisitos:** Windows 10 u 11 de 64 bits. Windows 8.1 es experimental.

## Qué trae

- **Dock** con grupos, vistas previas y varias pantallas
- **Inicio** con buscador, calculadora y conversor de unidades
- **Archivos** con vista rápida, colores de carpeta y la papelera de Windows
- **Calendario** con eventos y festivos del país, sin internet
- **Widgets**: CPU, RAM, gráfica, disco, red, reloj, notas y más
- **Sonido** por programa y ecualizador de seis bandas (el ecualizador necesita Equalizer APO)

![Calendario](capturas/calendario.jpg)

## Si algo se traba

`Ctrl + Alt + F12` o `Restaurar barra.bat` devuelven la barra de tareas de Windows. Al salir del programa, Windows queda como estaba.

## Privacidad

No envía nada por internet. Los ajustes se guardan en `%APPDATA%\EscritorioDM`.

## Compilar

Ejecuta `Compilar.bat`. Usa el compilador de C# que ya viene con Windows; no hay que instalar nada.

Los atajos y detalles están en [LEEME.txt](LEEME.txt).
