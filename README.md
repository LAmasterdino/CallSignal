# CallSignal

Aktuelle Version **1.5.0**.

CallSignal zeigt auf einem Windows-PC ein blinkendes Warndreieck mit einem
eingegebenen Grund an und spielt einen Signalton ab. Die mobile Weboberfläche
erlaubt das Auslösen aus dem lokalen Netzwerk.

## Installation und Bedienung

1. `CallSignal-Setup.exe` aus dem neuesten [GitHub-Release](https://github.com/LAmasterdino/CallSignal/releases/latest) starten.
2. Im selben Setup „Installieren“ oder „Deinstallieren“ wählen. Für die Installation
   lädt das Setup den aktuellen Offline-Installer von GitHub und prüft dessen
   SHA-256-Prüfsumme. Die Deinstallation öffnet den lokalen Deinstaller.
   Nach erfolgreicher Installation zeigt das Setup die lokalen Netzwerkadressen
   und die Adresse für diesen PC an.
   Mit „Aktualisieren“ prüft das Setup die installierte Version und lädt bei Bedarf
   das neueste Release. Einstellungen und Verknüpfungen bleiben erhalten.
   Beim Aktualisieren kann die Firewall für den Netzwerkzugriff repariert werden.
3. CallSignal starten und `http://localhost/` öffnen.
   Beim Start zeigt ein kleines Fenster den Fortschritt an.
4. Vom Handy im gleichen Netzwerk `http://IP-DES-PC/` öffnen und im Menü
   „Signal auslösen“ wählen. Dort Grund und Priorität einstellen.

## Prioritäten und Einstellungen

- **1** zeigt Dreieck und Sprechblase mit Grund an und spielt den Signalton ab.
- **2** zeigt nur das blinkende Dreieck an.
- **3** sendet eine normale Windows-Benachrichtigung mit dem Grund. Windows kann
  sie abhängig von den Benachrichtigungseinstellungen unterdrücken.
- **4** zeigt Dreieck und Text ohne Signalton an.

Im Tab „Einstellungen“ lassen sich Schriftgröße und Signalton ändern. Der bisherige
Standardton ist voreingestellt. Für einen eigenen Ton sind Frequenz und Dauer
einstellbar. Die Vorschau spielt den Ton am Windows-PC ab. Einstellungen werden
auf diesem PC gespeichert.

Ohne Internetzugang kann `CallSignal-Setup-Offline.exe` aus dem Release direkt
verwendet werden. Die installierte Version steht im Infobereich unter
„Über CallSignal“ und auf der Statusseite.

Der HTTP-Dienst verwendet standardmäßig Port 80. Ein anderer Port kann beim
Programmstart als Argument übergeben werden. In diesem Fall muss er auch in
der Browseradresse und gegebenenfalls in der Firewall-Regel stehen.

Der Installer kann eine Desktop-Verknüpfung und einen Start bei der
Windows-Anmeldung einrichten. Die optionale Firewall-Regel erlaubt TCP 80
für das lokale Subnetz im privaten Netzwerkprofil und benötigt Administratorrechte.
Für die Suche nach Installationen wird zusätzlich UDP 47831 freigegeben.
Über das Menü neben der Windows-Uhr lässt sich „Netzwerkzugriff reparieren“ wählen.
Windows muss das vertrauenswürdige Netzwerk als „Privat“ einstufen. Öffentliche
Netzwerke werden nicht freigegeben. Bei verwalteten PCs können Richtlinien die
Regeln verhindern. Handy und PC müssen sich im selben erreichbaren Netzwerk befinden.

Die Startseite sucht im lokalen Subnetz nach CallSignal-Installationen. Dort
lassen sich Namen ändern und Signale an eine ausgewählte Installation senden.
Die Suche benötigt UDP-Broadcasts. Gast-WLANs können Geräte voneinander trennen.
Jede Installation muss für die Suche und den Zugriff freigegeben sein.

Beim Start prüft CallSignal auf GitHub, ob eine neuere Version verfügbar ist.
Ein verfügbares Update wird im Menü neben der Uhr angezeigt. Die Installation
startet nach Bestätigung und prüft die SHA-256-Prüfsumme des Downloads.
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

Die Anwendung, der Online-Installer, der Offline-Installer, seine SHA-256-Datei
und der Deinstaller liegen anschließend unter `artifacts\Release\`.
Der Offline-Installer enthält Anwendung und Deinstaller als Ressourcen.
Die erzeugten Dateien sind nicht signiert. Die Prüfsumme schützt vor beschädigten
Downloads und stammt aus demselben Release wie der Installer.

## Release veröffentlichen

1. Version in `VersionInfo.cs` und diese Versionsangabe ändern.
2. `build.ps1` ausführen und die erzeugten Dateien prüfen.
3. Ein veröffentlichtes GitHub-Release mit passendem Tag, etwa `v1.2.0`, erstellen.
4. `CallSignal-Setup.exe`, `CallSignal-Setup-Offline.exe`,
   `CallSignal-Setup-Offline.exe.sha256` und `CallSignal-Deinstallieren.exe`
   aus `artifacts\Release\` als Release-Dateien hochladen.

Das Online-Setup verwendet GitHubs `releases/latest` und benötigt den
Offline-Installer und seine Prüfsumme mit den oben genannten Dateinamen.
Entwürfe und Vorabversionen werden von GitHub bei `latest` nicht ausgewählt.

## Dateien

- `CallSignal.cs` enthält Desktop-Anzeige, Ton, HTTP-Dienst und Autostart.
- `WebPages.cs` enthält die mobilen Webseiten.
- `Installer.cs` enthält Installation und Deinstallation.
- `OnlineSetup.cs` lädt und prüft den aktuellen Offline-Installer.
- `FirewallRules.cs` richtet die Regeln für TCP und UDP ein.
- `NetworkPeers.cs` findet Installationen im lokalen Netzwerk.
- `UpdateChecker.cs` prüft auf neue Releases und lädt bestätigte Updates.
- `NetworkAddresses.cs` ermittelt die lokalen IPv4-Adressen für die Installationsanzeige.
- `SignalPreferences.cs` prüft und speichert die Einstellungen.
- `VersionInfo.cs` enthält die Versionsnummer für Programm und Installer.
- `CallSignal.ico` ist das Programmsymbol.
- `build.ps1` erstellt die ausführbaren Dateien.
