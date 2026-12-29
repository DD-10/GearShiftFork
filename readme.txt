GearShift 2.7.7 - Optimizador, limpieza y control de GPU para Windows 10/11
========================================================================

QUE HACE
--------
Reune ajustes de rendimiento y baja latencia, limpieza, liberacion de memoria,
control de procesos y arranque, y afinado de GPU NVIDIA. La mayoria de los
ajustes guarda el estado anterior para poder revertirlos.

La configuracion guiada de Inicio ofrece tres niveles (Diario, Gamer y
Entusiasta) que combinan tweaks y limpieza Debloat seguros en un solo paso,
con respaldo automatico y opcion de iniciar el motor al terminar.

INSTALACION
-----------
El instalador copia GearShift a Program Files\GearShift y te deja activar el
motor en segundo plano y el arranque con Windows. La configuracion vive en
%AppData%\GearShift y los respaldos en %ProgramData%\GearShift.

Al desinstalar puedes elegir:
  * Eliminar todo (Full Remove): detiene el motor, quita el arranque, restaura
    los ajustes que tengan respaldo (incluidos ventilador, relojes y curva V/F)
    y borra la configuracion. Si algo falla, puedes reintentar o cancelar sin
    perder los respaldos.
  * Conservar ajustes (Keep tweaks): quita el programa y detiene el motor, pero
    deja los ajustes y los respaldos como estan.

VERSION PORTATIL
----------------
Descomprime el ZIP en cualquier carpeta y abre GearShift.exe como administrador.
No separes el EXE de sus DLL. La configuracion se guarda en la misma carpeta y
no se instalan tareas ni un motor residente.

REQUISITOS
----------
- Windows 10 u 11 (64 bits).
- Para controlar una GPU NVIDIA: driver con NVAPI y permisos de administrador.
- Compatible con GeForce GTX 900, GTX 10, serie GTX 16 y RTX: la interfaz de
  ventilador se elige automaticamente segun la generacion y las funciones que
  el driver no expone (rieles de voltaje, curva V/F) se omiten con un aviso
  claro en lugar de bloquear el resto de los ajustes.
- En portatiles, el control manual del ventilador queda bloqueado por seguridad.

LICENCIA
--------
Mira el archivo LICENSE que viene con la aplicacion.

