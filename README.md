# WAV2SID65

Windows-Werkzeug für die schrittweise Übertragung von WAV-Aufnahmen in SID-Musik für den MEGA65.

**Stage 1d · Basserkennung und Obertonunterdrückung** erkennt wiederholte Basstöne mit kurzen Pausen besser und berücksichtigt bei Akkorden auch den Einsatzzeitpunkt und das Stereobild. Die Änderungen sind automatisch in der Windows-Anwendung und der Kommandozeile aktiv.

Für eine Basslinie empfiehlt sich die **einstimmige Analyse der getrennten Bassspur**. Nach der lokalen KI-Trennung ist dieser Modus bereits ausgewählt. Für Akkorde wähle **Übrige Instrumente** und **Mehrstimmig**. Du kannst die Spuren anhören und erkannte Noten als MIDI und CSV exportieren. Beide Analysemodi funktionieren auch ohne KI. SID-Synthese und SID-Export folgen später.

## Schnellstart unter Windows

Vorausgesetzt wird das .NET Framework 4.8 oder 4.8.1 mit dem enthaltenen C#-Compiler. Für die optionale KI-Trennung brauchst du Windows x64, eine Internetverbindung für die erste Einrichtung und einige GB freien Platz. Eine separate Python-Installation oder Grafikkarte ist nicht erforderlich.

1. Repository klonen oder das GitHub-ZIP entpacken.
2. **WAV2SID65.cmd** doppelt anklicken. Das Skript kompiliert die Programme lokal im Unterordner `bin` und öffnet die Windows-Anwendung. Zum erneuten Start ohne Build genügt `bin\WAV2SID65.exe`.
3. Mit **WAV öffnen** eine Aufnahme wählen oder sie ins Fenster ziehen. **Mehrstimmig** ist voreingestellt. Beim Umschalten wird die geöffnete Datei automatisch neu analysiert.
4. Über **MIDI speichern** oder **CSV speichern** einen neuen Dateinamen wählen. Existierende Dateien bleiben erhalten.

Die Analyse läuft lokal. Zum Ausprobieren eignet sich ein einzelner, klar gehaltener C-Dur-Dreiklang (C4, E4, G4). Die Tabelle sollte drei zeitlich überlappende Zeilen mit den MIDI-Nummern 60, 64 und 67 enthalten. In einer MIDI-Pianorolle sind die drei Töne übereinander sichtbar.

## Eine Aufnahme in vier Spuren trennen

1. **KI einrichten** anklicken oder einmalig `KI-einrichten.cmd` ausführen. Die Einrichtung lädt mehrere hundert MB und prüft das Modell mit einem erzeugten 110-Hz-Ton. Das kann einige Minuten dauern.
2. WAV-Datei öffnen, **KI-Spuren trennen** wählen und einen neuen Ordnernamen angeben. Für `Lied.wav` ist `Lied.spuren` neben der Aufnahme voreingestellt. Ein bestehender Ordner wird nicht überschrieben.
3. Die Trennung läuft auf der CPU. Der Fortschritt wird abschnittsweise angezeigt. **Abbrechen** beendet die Verarbeitung nach dem laufenden Abschnitt. Erst nach Prüfung aller vier WAV-Dateien wird der Zielordner sichtbar.
4. Nach Abschluss ist der Bass ausgewählt. Über die Liste kannst du zwischen Original und Einzelspuren wechseln. **Anhören** spielt die ausgewählte Aufnahme ab, **Stopp** beendet die Wiedergabe. **Spurordner** öffnet die vier WAV-Dateien im Explorer.
5. Für jede tonale Spur lassen sich MIDI und CSV separat speichern. Mit **Mehrstimmig** kannst du die Vorauswahl wechseln. Der MIDI-Export enthält immer nur die aktuell analysierte Aufnahme.

| Auswahl | Datei | Vorauswahl |
| --- | --- | --- |
| Gesang | `vocals.wav` | einstimmig |
| Bass | `bass.wav` | einstimmig |
| Schlagzeug | `drums.wav` | nur WAV und Wiedergabe, keine Drum-MIDI-Erkennung |
| Übrige Instrumente | `other.wav` | mehrstimmig mit bis zu sechs Tönen |

Beim erneuten Öffnen des Originals erkennt das Programm die vier Spuren im voreingestellten Ordner, wenn sie mindestens so neu sind wie das Original. Bei anderen Ordnernamen kannst du die einzelnen WAV-Dateien direkt öffnen. Windows kann manche Formate des Originals nicht direkt abspielen. Die vier Ausgaben sind Stereo-WAV mit 44,1 kHz und 16 Bit PCM.

### Modell und Grenzen

Die Einrichtung legt uv, eine eigene Python-3.12-Umgebung, PyTorch und TorchAudio 2.8 für CPU sowie [Hybrid Demucs](https://docs.pytorch.org/audio/2.8.0/tutorials/hybrid_demucs_tutorial.html) unter `.ki` im Projekt ab. Die Pakete und Modellgewichte werden unter anderem von PyPI, GitHub und PyTorch bezogen. Nach erfolgreicher Einrichtung stehen sie lokal bereit. Die WAV-Datei wird nicht hochgeladen. Bei Installationsfehlern zeigt `KI-einrichten.cmd` die vollständige Meldung an.

Das Modell `HDEMUCS_HIGH_MUSDB_PLUS` schätzt vier Instrumentengruppen. Gitarre, Klavier und Synthesizer können in derselben Begleitspur liegen. Übersprechen und Artefakte sind möglich, besonders bei elektronischer Musik oder ungewöhnlichen Klangfarben. Ein erfolgreicher Modelltest bestätigt die Verarbeitung und das Dateiformat, nicht die Qualität bei einer konkreten Aufnahme.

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
- Mehrstimmig berücksichtigt die Erkennung neben Frequenz und Pegel auch das Zusammenspiel mehrerer Teiltöne. Ein eigener Einsatz oder eine deutlich andere Position im Stereobild spricht für eine eigenständige Stimme. Gleichzeitig gespielte Oktaven aus derselben Richtung können dennoch mit Obertönen verwechselt werden. Sehr nahe Basstöne können zu einem Ton verschmelzen.
- Bei einstimmigen Wiederholungen prüft das Programm kurze Aussetzer auf eine Pause oder einen erneuten Anschlag. Bleibt die Tonhöhe durchgängig stabil, können sehr kurze Pausen weiterhin unentdeckt bleiben. Hall, sehr leise Signale und schnelle Tonhöhenwechsel erschweren die Analyse.
- Im Gesamtmix können Schlagzeugresonanzen als tiefe Töne erscheinen. Die getrennten Spuren helfen beim Gegenhören. Die Anzahl der exportierten Noten allein sagt wenig über die Qualität der Erkennung aus.
- Zeitraster und Mindestdauer betragen mehrstimmig 20 und 100 ms, einstimmig 10 und 60 ms. Insbesondere weiche Einsätze und ausklingende Töne können zeitlich abweichen.

## Kommandozeile und Tests

Im Projektordner in PowerShell ausführen.

```powershell
.\build.cmd test
.\bin\WAV2SID65-CLI.exe "D:\Audio\Aufnahme.wav"
.\bin\WAV2SID65-CLI.exe "D:\Audio\Aufnahme.wav" "D:\Audio\Aufnahme.noten.csv"
.\bin\WAV2SID65-CLI.exe --poly "D:\Audio\Akkorde.wav" "D:\Audio\Akkorde.mid"
.\KI-einrichten.cmd
.\bin\WAV2SID65-CLI.exe --separate "D:\Audio\Lied.wav"
.\bin\WAV2SID65-CLI.exe "D:\Audio\Lied.spuren\bass.wav" "D:\Audio\Bass.mid"
.\bin\WAV2SID65-CLI.exe --poly "D:\Audio\Lied.spuren\other.wav" "D:\Audio\Begleitung.mid"
```

Die CLI bleibt ohne `--poly` einstimmig. Die Endung `.mid` oder `.midi` wählt den MIDI-Export. Sonst wird CSV geschrieben, ohne Ausgabepfad direkt auf die Standardausgabe. Statusmeldungen gehen an den Fehlerkanal. Rückgabewert 0 bedeutet Erfolg, auch bei Stille mit leerer Notenliste. 1 kennzeichnet einen Verarbeitungsfehler und 2 ungültige Argumente.

Mit `--separate` ist der optionale zweite Pfad der neu anzulegende Spurordner. Die CLI schreibt dessen Pfad auf die Standardausgabe und Fortschrittsmeldungen auf den Fehlerkanal. Strg+C fordert einen Abbruch an.

Stage 1d prüft erneut angeschlagene Basstöne, kurze Pausen, Tremolo, echte Oktavwechsel und kurze Oktavfehler. Weitere Tests kombinieren ausgeprägte Obertöne mit leisen, versetzten oder räumlich getrennten Akkordtönen. Sie laufen mit `.\build.cmd test` ohne KI oder externe Aufnahmen.

Stage 1c ergänzt Prüfungen der Spurausgabe und Fehlerbehandlung. Nach der Einrichtung kannst du die Tests der Überblendungen mit `.\.ki\env\Scripts\python.exe tests\test_separation.py` und den Modelltest mit `.\.ki\env\Scripts\python.exe -I -X utf8 ai\separate.py --check` wiederholen.

Stage 1b prüft unter anderem Dreiklänge bei acht Abtastraten, sechs gleichzeitige Töne, leise Akkordtöne, Überlappungen, erneute Anschläge und die Struktur und Zeitpositionen der exportierten MIDI-Ereignisse.

Der Testlauf erzeugt temporäre Prüfsignale, darunter alle 61 Halbtöne von A1 bis A6 bei acht Abtastraten. Er prüft auch PCM- und Float-Formate, gegenphasiges Stereo, Obertöne, Vibrato, Verstimmung, Pausen, direkte Tonwechsel, Stille, Rauschen, ungültige Dateien und den Schutz vorhandener Dateien. Die synthetischen Tests messen keine allgemeine Trefferquote für echte Musikaufnahmen.

## Aufbau

- `src/Separation.cs` startet und überwacht den lokalen Python-Prozess und prüft die vier Ausgabedateien. `ai/separate.py` liest die ursprünglichen Audiodaten, resampelt fortlaufend auf 44,1 kHz und verarbeitet acht Sekunden pro Modellaufruf mit einer Sekunde Überblendung.

- `src/Wave.cs` liest WAV-Blöcke und reduziert die Abtastrate für die Analyse durch Mittelung kleiner Samplegruppen.
- `src/Pitch.cs` schätzt die Grundfrequenz mit einer Variante des YIN-Verfahrens. Die Analyse vergleicht 24-ms-Fenster bei verschiedenen Zeitverschiebungen und verfeinert das Minimum durch quadratische Interpolation. Der Pegelfilter liegt bei −60 dBFS RMS ohne Gleichanteil. Mindestens sechs passende Frames bilden eine Note. Bei einer Lücke prüft die Analyse den Pegelverlauf in 5-ms-Schritten. Ohne erneuten Anschlag kann sie bis zu 20 ms überbrücken. Kurze Sprünge um genau eine Oktave nach oben dürfen bis zu 50 ms dauern, wenn auf beiden Seiten mindestens 30 ms derselben Tonhöhe liegen.
- `src/PolyPitch.cs` analysiert überlappende Hann-Fenster von 180 ms mit einer 4096-Punkt-FFT. Die Erkennung prüft auch leise Grundtöne unter kräftigen geraden und ungeraden Teiltönen. Sie verfolgt die spektralen Maxima zeitlich, bevor sie bis zu sechs Stimmen auswählt. Bei ähnlich starken Kandidaten haben bereits klingende Töne einen kleinen Vorrang.
- `src/Analysis.cs` stellt die gemeinsame Notenliste und den CSV-Export bereit. `src/Midi.cs` schreibt Standard-MIDI-Dateien. `src/Window.cs` und `src/Cli.cs` greifen auf dieselbe Analyse zu.
- `tests/Tests.cs` enthält die automatisierten Prüfungen.

## Lizenz

GNU GPL v3, siehe [LICENSE](LICENSE).
