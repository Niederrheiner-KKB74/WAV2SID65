# WAV2SID65

Windows-Werkzeug für die schrittweise Übertragung von WAV-Aufnahmen in SID-Musik für den MEGA65.

**Stage 1b · Mehrstimmige Notenerkennung und MIDI-Export** analysiert bis zu sechs gleichzeitig erklingende Töne. Die einstimmige Analyse aus Stage 1a bleibt für einzelne Melodien verfügbar. Beide Modi exportieren MIDI und CSV. Instrumententrennung, SID-Synthese und SID-Export sind spätere Schritte.

## Schnellstart unter Windows

Vorausgesetzt wird das .NET Framework 4.8 oder 4.8.1 mit dem enthaltenen C#-Compiler. Es werden keine NuGet-Pakete, Python-Installation oder Cloud-Dienste benötigt.

1. Repository klonen oder das GitHub-ZIP entpacken.
2. **WAV2SID65.cmd** doppelt anklicken. Das Skript kompiliert die Programme lokal im Unterordner `bin` und öffnet die Windows-Anwendung. Zum erneuten Start ohne Build genügt `bin\WAV2SID65.exe`.
3. Mit **WAV öffnen** eine Aufnahme wählen oder sie ins Fenster ziehen. **Mehrstimmig** ist voreingestellt. Beim Umschalten wird die geöffnete Datei automatisch neu analysiert.
4. Über **MIDI speichern** oder **CSV speichern** einen neuen Dateinamen wählen. Existierende Dateien bleiben erhalten.

Die Analyse läuft lokal. Zum Ausprobieren eignet sich ein einzelner, klar gehaltener C-Dur-Dreiklang (C4, E4, G4). Die Tabelle sollte drei zeitlich überlappende Zeilen mit den MIDI-Nummern 60, 64 und 67 enthalten. In einer MIDI-Pianorolle sind die drei Töne übereinander sichtbar.

## MIDI-Export

Die Datei enthält eine gemeinsame Spur auf MIDI-Kanal 1 (Standard MIDI File Typ 0, 480 Ticks pro Viertelnote). Die Zeitbasis beträgt 120 BPM. Sie dient der Umrechnung von Sekunden in Ticks. Das Programm schätzt kein Songtempo und verschiebt die Noten auf kein Taktraster. Die erkannten Start- und Endzeiten, Pausen und die Gesamtdauer bleiben bis auf die Tick-Rundung erhalten.

Im mehrstimmigen Modus richtet sich die Anschlagstärke nach dem geschätzten Pegel relativ zum lautesten Ton. Einstimmig ist sie konstant 96. Jeder Ton wird als nächster MIDI-Halbton ausgegeben. Cent-Abweichungen bleiben in der CSV erhalten. Es gibt keine Pitch-Bends, Instrumentenzuordnung oder automatische Trennung nach Stimmen.

## So liest du die Tabelle

| Spalte | Bedeutung |
| --- | --- |
| Start, Ende, Dauer | Sekunden ab Beginn der WAV-Datei, einschließlich vorausgehender Stille |
| Note, MIDI | Nächster gleichstufiger Halbton bei A4 = 440 Hz. C4 = 60. Das internationale B entspricht dem deutschen H. |
| Hz | Median der geschätzten Grundfrequenzen des Tons |
| Cent | Abweichung vom angezeigten Halbton. Positive Werte liegen darüber. 100 Cent ergeben einen Halbton. |
| dBFS (mehrstimmig) | Geschätzter Spitzenpegel der erkannten Spektrallinie bezogen auf digitale Vollaussteuerung |
| Periodizität (einstimmig) | Regelmäßigkeit des Signals. Ein hoher Wert ist keine Garantie für eine korrekte Note. |

CSV verwendet UTF-8 mit BOM, Semikolon als Feldtrenner und Dezimalkomma. Die letzte Spalte enthält je nach Modus den Pegel oder die Periodizität als Zahl von 0 bis 1.

## Eingabe und Grenzen

- RIFF/WAVE, PCM mit 8, 16, 24 oder 32 Bit oder IEEE Float32, auch WAVE_FORMAT_EXTENSIBLE mit diesen Unterformaten. Ein Datenblock, 8 bis 192 kHz, maximal 30 Minuten.
- Mono oder Stereo. Die mehrstimmige Analyse wertet Summe und Differenz beider Kanäle gemeinsam aus. Die einstimmige Analyse wählt das energiereichere Signal.
- Zielbereich A1 bis A6 (55 bis 1.760 Hz). Mehrstimmig eignen sich klare Akkorde und getrennt einsetzende Töne. Einstimmig eignet sich für eine einzelne Melodie, Pfeifen oder eine Gesangsstimme.
- Die mehrstimmige Erkennung unterscheidet Obertöne und gespielte Noten anhand ihrer Frequenz und Stärke. Eine leise höhere Oktave kann als Oberton entfallen. Sehr nahe Basstöne können zu einem Ton verschmelzen. Bei fertigen Mischungen sind zusätzliche oder fehlende Noten zu erwarten.
- Starke Obertöne, Hall, sehr leise Signale, weite Tonhöhenbewegungen und perkussive Klänge können die Erkennung stören. Wiederholungen ohne erkennbare Lücke können zusammenfallen.
- Zeitraster und Mindestdauer betragen mehrstimmig 20 und 100 ms, einstimmig 10 und 60 ms. Insbesondere weiche Einsätze und ausklingende Töne können zeitlich abweichen.

## Kommandozeile und Tests

Im Projektordner in PowerShell ausführen.

```powershell
.\build.cmd test
.\bin\WAV2SID65-CLI.exe "D:\Audio\Aufnahme.wav"
.\bin\WAV2SID65-CLI.exe "D:\Audio\Aufnahme.wav" "D:\Audio\Aufnahme.noten.csv"
.\bin\WAV2SID65-CLI.exe --poly "D:\Audio\Akkorde.wav" "D:\Audio\Akkorde.mid"
```

Die CLI bleibt ohne `--poly` einstimmig. Die Endung `.mid` oder `.midi` wählt den MIDI-Export. Sonst wird CSV geschrieben, ohne Ausgabepfad direkt auf die Standardausgabe. Statusmeldungen gehen an den Fehlerkanal. Rückgabewert 0 bedeutet Erfolg, auch bei Stille mit leerer Notenliste. 1 kennzeichnet einen Verarbeitungsfehler und 2 ungültige Argumente.

Stage 1b prüft unter anderem Dreiklänge bei acht Abtastraten, sechs gleichzeitige Töne, leise Akkordtöne, Überlappungen, erneute Anschläge und die Struktur und Zeitpositionen der exportierten MIDI-Ereignisse.

Der Testlauf erzeugt temporäre Prüfsignale, darunter alle 61 Halbtöne von A1 bis A6 bei acht Abtastraten. Er prüft auch PCM- und Float-Formate, gegenphasiges Stereo, Obertöne, Vibrato, Verstimmung, Pausen, direkte Tonwechsel, Stille, Rauschen, ungültige Dateien und den Schutz vorhandener Dateien. Die synthetischen Tests messen keine allgemeine Trefferquote für echte Musikaufnahmen.

## Aufbau

- `src/Wave.cs` liest WAV-Blöcke und reduziert die Abtastrate für die Analyse durch Mittelung kleiner Samplegruppen.
- `src/Pitch.cs` schätzt die Grundfrequenz mit einer Variante des YIN-Verfahrens. Die Analyse vergleicht 24-ms-Fenster bei verschiedenen Zeitverschiebungen und verfeinert das Minimum durch quadratische Interpolation. Der Pegelfilter liegt bei −60 dBFS RMS ohne Gleichanteil. Mindestens sechs passende Frames bilden eine Note. Bis zu zwei abweichende Frames werden überbrückt, wenn dieselbe Tonhöhe zurückkehrt.
- `src/PolyPitch.cs` analysiert überlappende Hann-Fenster von 180 ms mit einer 4096-Punkt-FFT. Es interpoliert spektrale Maxima, filtert schwächere Obertöne und verfolgt die verbleibenden Tonhöhen unabhängig voneinander.
- `src/Analysis.cs` stellt die gemeinsame Notenliste und den CSV-Export bereit. `src/Midi.cs` schreibt Standard-MIDI-Dateien. `src/Window.cs` und `src/Cli.cs` greifen auf dieselbe Analyse zu.
- `tests/Tests.cs` enthält die automatisierten Prüfungen.

## Lizenz

GNU GPL v3, siehe [LICENSE](LICENSE).
