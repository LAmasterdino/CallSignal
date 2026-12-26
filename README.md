# CallSignal

Eine Windows-Anwendung für lokale Signale. Ein kleiner HTTP-Dienst stellt eine
mobile Weboberfläche bereit. Beim Auslösen erscheinen ein blinkendes
Warndreieck und der eingegebene Grund auf den angeschlossenen Monitoren. Dazu
erklingt ein Signalton.

## Bedienung

1. `CallSignal-Setup.exe` starten und die gewünschten Optionen auswählen.
2. CallSignal muss auf dem Windows-PC laufen. Die Seite ist unter
   `http://localhost/` erreichbar.
3. Vom Handy im gleichen lokalen Netzwerk `http://IP-DES-PC/` öffnen.
4. Im Menü „Signal auslösen“ wählen, einen Grund eingeben und absenden.

Der HTTP-Dienst verwendet standardmäßig Port 80. Ein anderer Port kann beim
Programmstart als Argument übergeben werden. In diesem Fall muss er auch in
der Browseradresse und gegebenenfalls in der Firewall-Regel stehen.

Der Installer kann eine Desktop-Verknüpfung und einen Start bei der
Windows-Anmeldung einrichten. Die optionale Firewall-Regel erlaubt TCP 80
für das lokale Subnetz im privaten Netzwerkprofil und benötigt Administratorrechte.
Die Weboberfläche hat keine Anmeldung. Sie sollte nur in einem vertrauenswürdigen
lokalen Netzwerk erreichbar sein und nicht ins Internet freigegeben werden.

## Deinstallation

`Deinstallieren.exe` im Installationsordner oder den separaten Deinstaller
`CallSignal-Deinstallieren.exe` starten. Entfernt werden das installierte
Programm, seine zugehörigen Verknüpfungen und die vom Setup eingerichtete
Firewall-Regel. Gespeicherte Einstellungen lassen sich optional entfernen.
Lose, früher verwendete Programmdateien bleiben erhalten.

## Projekt bauen

Voraussetzungen sind Windows und .NET Framework 4.x mit dem C#-Compiler
`csc.exe`. Es werden keine zusätzlichen NuGet-Pakete benötigt.

```powershell
.\build.ps1
```

Die Anwendung, der Installer und der Deinstaller liegen anschließend unter
`artifacts\Release\`. Der Installer enthält Anwendung und Deinstaller als
Ressourcen. Die erzeugten Dateien sind nicht signiert.

## Dateien

- `CallSignal.cs` enthält Desktop-Anzeige, Ton, HTTP-Dienst und Autostart.
- `WebPages.cs` enthält die mobilen Webseiten.
- `Installer.cs` enthält Installation und Deinstallation.
- `CallSignal.ico` ist das Programmsymbol.
- `build.ps1` erstellt die ausführbaren Dateien.
