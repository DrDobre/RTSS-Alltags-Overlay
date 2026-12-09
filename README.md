# RTSS Alltags-Overlay

Ein kompaktes Overlay für **RivaTuner Statistics Server (RTSS)** mit allen wichtigen Werten,
plus ein kleines Programm, das das Overlay **auch auf dem Desktop** anzeigt, also ohne laufendes Spiel.

```
SYSTEMMONITOR                       14:32:05
CPU          23 %   58 °C   65 W   4800 MHz
CPU Kern max 41 %
GPU          97 %   66 °C  280 W   2700 MHz
VRAM         54 %   70 °C   8.6 GB
RAM          41 %           13.1 GB
GPU-Fan      45 %           1450 RPM
CPU-Fan 1100 RPM          Case-Fan 900 RPM
[ CPU-Last-Graph ]  [ GPU-Last-Graph ]
```

Reiner Hardware-Monitor im Stil von HWiNFO: keine FPS oder Frametime, nur nützliche Systemwerte.
„CPU Kern max“ zeigt den am stärksten ausgelasteten Kern und macht so Engpässe bei einem einzelnen Kern sichtbar.

Werte färben sich gelb und dann rot, wenn es kritisch wird (z. B. CPU ab 70 °C / 85 °C, GPU ab 70 °C / 83 °C).

## Inhalt

| Datei | Zweck |
|---|---|
| `rtss/alltag.ovl` | Overlay-Layout für den RTSS Overlay Editor |
| `OverlayFenster.exe` (unter **Releases**) | Fertiges Programm für die Anzeige auf dem Desktop |
| `src/OverlayFenster.cs` | Quellcode des Programms |

## Voraussetzungen

- Windows 10 oder 11
- [RivaTuner Statistics Server](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/), Version 7.3.5 oder neuer (enthält das Overlay-Editor-Plugin)
- Optional für Mainboard-Lüfter (CPU-/Gehäuselüfter): [HWiNFO64](https://www.hwinfo.com/) mit aktiviertem **Shared Memory Support**

## 1. Overlay in RTSS einrichten

1. `rtss/alltag.ovl` herunterladen und kopieren nach
   `C:\Program Files (x86)\RivaTuner Statistics Server\Plugins\Client\Overlays\`
   (dafür sind Administratorrechte nötig)
2. RTSS öffnen → **Setup** → **Plugins** → Haken bei **OverlayEditor.dll** setzen, dann Doppelklick darauf
3. Im Overlay Editor: **Layouts → Load → alltag.ovl**, dann den Editor schließen
4. Im RTSS-Hauptfenster: **Global** auswählen, **Show On-Screen Display = On**,
   **Application detection level = Low** oder **Medium**

Ab jetzt erscheint das Overlay in jedem Spiel.

## 2. Overlay auf dem Desktop (OverlayFenster)

RTSS kann nur in 3D-Programme zeichnen. `OverlayFenster.exe` ist ein winziges, unsichtbares OpenGL-Fenster,
das immer im Vordergrund bleibt und in das RTSS sein Overlay zeichnet.

1. `OverlayFenster.exe` unter **Releases** herunterladen und in einen eigenen Ordner legen
   (z. B. `Dokumente\OverlayFenster`), dort speichert es seine Einstellungen
2. Starten. Nach ca. 15 Sekunden (RTSS-Verzögerung) erscheint das Overlay oben links
3. Bedienung über das **Balken-Symbol im Infobereich** (rechte Maustaste):
   - **Durchklicken**: Mausklicks gehen durch das Fenster. Ausschalten, um es mit der Maus zu verschieben
   - **Position**: in eine der vier Ecken setzen
   - **Größe**: skaliert den Inhalt auf 75 %, 100 %, 150 % oder 200 %
   - **Hintergrund**: durchsichtig oder schwarz
   - **Mit Windows starten**, **Ein-/Ausblenden** (auch per Doppelklick aufs Symbol), **Beenden**

Das Fenster aktualisiert sich einmal pro Sekunde und kostet praktisch keine Leistung.

> Windows SmartScreen warnt eventuell beim ersten Start, weil die EXE nicht signiert ist
> („Weitere Informationen“ → „Trotzdem ausführen“). Wer lieber selbst kompiliert: siehe unten.

## Selbst kompilieren

Kein Visual Studio nötig, der C#-Compiler ist in Windows enthalten:

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /codepage:65001 /target:winexe /platform:x64 /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:OverlayFenster.exe src\OverlayFenster.cs
```

## Problemlösung

- **Kein Overlay im Fenster/Spiel**: Läuft RTSS? Ist *Application detection level* nicht auf *None*?
  Ist *Show On-Screen Display* an? Nach dem Start ca. 15 Sekunden warten.
- **CPU-/Gehäuselüfter fehlen**: HWiNFO64 starten und *Shared Memory Support* aktivieren. Lüfternamen
  unterscheiden sich je Mainboard. Im Overlay Editor unter **Data sources** die Quellen „CPU fan“ /
  „Case fan“ per Doppelklick auf den richtigen Sensor umstellen (auch über *LibreHardwareMonitor* möglich).
- **Overlay zu groß/klein**: Im Desktop-Fenster über **Größe** im Tray-Menü. In Spielen über den Regler *On-Screen Display zoom* in RTSS.
- **GPU FAN 0 %**: Viele Grafikkarten stoppen die Lüfter im Leerlauf, das ist normal.

## Lizenz

MIT, siehe [LICENSE](LICENSE).
