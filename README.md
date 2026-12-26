# WAV2SID65

Windows-Werkzeug für die schrittweise Übertragung von WAV-Aufnahmen in SID-Musik für den MEGA65.

**Stage 1a · Einstimmige Notenerkennung** liest eine WAV-Datei und zeigt die erkannten Töne mit Position, Länge und Stimmung an. Das Ergebnis lässt sich als CSV speichern. Die MIDI-Spalte enthält die Nummer des Tons. Mehrstimmigkeit, MIDI-Dateien, SID-Synthese und SID-Export folgen in späteren Stufen.

## Schnellstart unter Windows

Vorausgesetzt wird das .NET Framework 4.8 oder 4.8.1 mit dem enthaltenen C#-Compiler. Es werden keine NuGet-Pakete, Python-Installation oder Cloud-Dienste benötigt.

1. Repository klonen oder das GitHub-ZIP entpacken.
2. **WAV2SID65.cmd** doppelt anklicken. Das Skript kompiliert die Programme lokal im Unterordner `bin` und öffnet die Windows-Anwendung. Zum erneuten Start ohne Build genügt `bin\WAV2SID65.exe`.
3. Mit **WAV öffnen** eine Aufnahme wählen oder sie ins Fenster ziehen. Zum ersten Ausprobieren einen einzelnen, gleichmäßigen Ton ohne Begleitung verwenden.
4. Über **CSV speichern** einen neuen Dateinamen wählen. Existierende Dateien bleiben erhalten.

Die Analyse läuft lokal. Bei einem 440-Hz-Prüfton von einer Sekunde sollte eine Zeile mit A4, MIDI-Nummer 69 und rund einer Sekunde Dauer erscheinen. Für zwei getrennte Anschläge desselben Tons beim ersten Versuch etwa 100 ms Pause lassen.

## So liest du die Tabelle

| Spalte | Bedeutung |
| --- | --- |
| Start, Ende, Dauer | Sekunden ab Beginn der WAV-Datei, einschließlich vorausgehender Stille |
| Note, MIDI | Nächster gleichstufiger Halbton bei A4 = 440 Hz. C4 = 60. Das internationale B entspricht dem deutschen H. |
| Hz | Median der geschätzten Grundfrequenzen des Tons |
| Cent | Abweichung vom angezeigten Halbton. Positive Werte liegen darüber. 100 Cent ergeben einen Halbton. |
| Periodizität | Regelmäßigkeit des Signals. Ein hoher Wert ist keine Garantie für eine korrekte Note. |

CSV verwendet UTF-8 mit BOM, Semikolon als Feldtrenner, Dezimalkomma und Periodizität als Zahl von 0 bis 1. Pausen ergeben sich aus der Zeit zwischen zwei Noten.

## Eingabe und Grenzen

- RIFF/WAVE, PCM mit 8, 16, 24 oder 32 Bit oder IEEE Float32, auch WAVE_FORMAT_EXTENSIBLE mit diesen Unterformaten. Ein Datenblock, 8 bis 192 kHz, maximal 30 Minuten.
- Mono oder Stereo. Bei Stereo wird das energiereichere der beiden Signale aus Summe und Differenz verwendet, damit gegenphasige Kanäle sich nicht auslöschen.
- Zielbereich A1 bis A6 (55 bis 1.760 Hz). Geeignet für einzeln gespielte Melodien, Pfeifen oder eine einzelne Gesangsstimme. Bei Akkorden oder fertigen Mischungen können falsche Noten entstehen.
- Starke Obertöne, Hall, sehr leise Signale, weite Tonhöhenbewegungen und perkussive Klänge können die Erkennung stören. Wiederholungen ohne erkennbare Lücke können zusammenfallen.
- Jede Zeitposition ist eine Schätzung im 10-ms-Raster. Insbesondere weiche Einsätze und ausklingende Töne können zeitlich abweichen.

## Kommandozeile und Tests

Im Projektordner in PowerShell ausführen.

```powershell
.\build.cmd test
.\bin\WAV2SID65-CLI.exe "D:\Audio\Aufnahme.wav"
.\bin\WAV2SID65-CLI.exe "D:\Audio\Aufnahme.wav" "D:\Audio\Aufnahme.noten.csv"
```

Ohne zweiten Parameter erscheint die CSV auf der Standardausgabe. Statusmeldungen gehen an den Fehlerkanal. Rückgabewert 0 bedeutet Erfolg, auch bei Stille mit leerer Notenliste. 1 kennzeichnet einen Verarbeitungsfehler und 2 ungültige Argumente.

Der Testlauf erzeugt temporäre Prüfsignale, darunter alle 61 Halbtöne von A1 bis A6 bei acht Abtastraten. Er prüft auch PCM- und Float-Formate, gegenphasiges Stereo, Obertöne, Vibrato, Verstimmung, Pausen, direkte Tonwechsel, Stille, Rauschen, ungültige Dateien und den Schutz vorhandener Dateien. Die synthetischen Tests messen keine allgemeine Trefferquote für echte Musikaufnahmen.

## Aufbau

- `src/Wave.cs` liest WAV-Blöcke und reduziert die Abtastrate für die Analyse durch Mittelung kleiner Samplegruppen.
- `src/Pitch.cs` schätzt die Grundfrequenz mit einer Variante des YIN-Verfahrens. Die Analyse vergleicht 24-ms-Fenster bei verschiedenen Zeitverschiebungen und verfeinert das Minimum durch quadratische Interpolation. Der Pegelfilter liegt bei −60 dBFS RMS ohne Gleichanteil. Mindestens sechs passende Frames bilden eine Note. Bis zu zwei abweichende Frames werden überbrückt, wenn dieselbe Tonhöhe zurückkehrt.
- `src/Analysis.cs` stellt die gemeinsame Notenliste und den CSV-Export bereit. `src/Window.cs` und `src/Cli.cs` greifen auf dieselbe Analyse zu.
- `tests/Tests.cs` enthält die automatisierten Prüfungen.

## Lizenz

GNU GPL v3, siehe [LICENSE](LICENSE).
