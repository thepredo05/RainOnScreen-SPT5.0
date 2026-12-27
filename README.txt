Rain on Screen 1.0 (SPT 5.0 client mod)

Rain wets your visor: drops, running water, fog and condensation. Wipe it with your hand.
It only shows with something in front of your eyes: a lowered helmet visor, a mask with lenses
or any glasses. With your eyes uncovered you get Tarkov's own drops.
The water stays on the visor until you wipe it, even indoors.

Install:
    copy LluviaEnPantalla.dll to
    <SPT>/BepInEx/plugins/LluviaEnPantalla/

Key: J wipes the visor. You can change it in the settings.
Settings: F12 in game. Test options and the debug window are in the DEBUG section.
Errors: <SPT>/BepInEx/LogOutput.log

Build from source (.NET 10 SDK, and SPT 5.0 started at least once):
    dotnet build -c Release -p:SPTPath="/path/to/SPT"
    The DLL is created in bin/Release/net10.0/
