# WAV2SID65

Windows-Werkzeug für die schrittweise Übertragung von WAV-Aufnahmen in SID-Musik für den MEGA65.

**Stage 1f** bereinigt die Begleitung beim mehrspurigen Export. Ziehe einen Ordner mit den vier getrennten WAV-Spuren ins Fenster. Mit **Alle Spuren · bereinigt** erhältst du die neue Auswertung. Für den direkten Vergleich wähle **Alle Spuren · wie 1e**. Beide Ansichten lassen sich als mehrspurige MIDI-Datei oder CSV speichern. Bereits getrennte Spuren kannst du ohne KI-Installation auswerten.

Für die Basslinie allein wähle **Bass**, für Akkorde **Übrige Instrumente**. Auch eine einzelne WAV-Datei lässt sich wie bisher einstimmig oder mehrstimmig untersuchen. SID-Synthese und SID-Export folgen später.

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
4. Nach der Trennung ist **Alle Spuren · bereinigt** ausgewählt. Die zweite Statuszeile zeigt, wie viele Begleitnoten die Bereinigung entfernt oder verbunden hat. **MIDI speichern** exportiert die vier Instrumentengruppen zusammen. **CSV speichern** zeigt für jedes Ereignis die Spur, den Kanal und die Anschlagstärke.
5. Über die Liste kannst du zum Original oder zu einer einzelnen Spur wechseln. **Anhören** spielt die ausgewählte WAV-Datei ab, **Stopp** beendet die Wiedergabe. In der Gesamtansicht kannst du das Original anhören, sofern du es geöffnet hast. Eine MIDI-Vorschau ist nicht eingebaut. **Spurordner** öffnet die vier Dateien im Explorer.

| Auswahl | Datei | Analyse |
| --- | --- | --- |
| Gesang | `vocals.wav` | einstimmig |
| Bass | `bass.wav` | einstimmig |
| Schlagzeug | `drums.wav` | einzeln zum Anhören, Anschläge im gemeinsamen Export |
| Übrige Instrumente | `other.wav` | mehrstimmig mit bis zu sechs Tönen |
| Alle Spuren · bereinigt | alle vier Dateien | gemeinsame Auswertung mit zusätzlicher Bereinigung der Begleitung |
| Alle Spuren · wie 1e | alle vier Dateien | gemeinsame Auswertung nach dem Verfahren aus Stage 1e |

Beim erneuten Öffnen des Originals erkennt das Programm die vier Spuren im voreingestellten Ordner, wenn sie mindestens so neu sind wie das Original. Du kannst auch einen vollständigen Spurordner ins Fenster ziehen oder eine darin enthaltene WAV-Datei öffnen und eine der beiden Ansichten für **Alle Spuren** wählen. Die vier Dateien müssen gleichzeitig beginnen und dieselbe Länge und Abtastrate haben. Demucs erzeugt Stereo-WAV mit 44,1 kHz und 16 Bit PCM. Windows kann manche Formate des Originals nicht direkt abspielen.

### Wie die Spuren zusammenspielen

Das Programm sucht Tonhöhen in Gesang, Bass und Begleitung. Auf der Schlagzeugspur erkennt es Anschläge in drei Frequenzbereichen. So gelangen die Resonanzen einer isolierten Trommel nicht als zusätzliche Melodietöne ins MIDI.

Bei jedem erkannten Ton vergleicht es Pegel, Phase und Stereobild der vier Spuren am Anfang, in der Mitte und am Ende des Tons. Nur leise, sehr ähnliche Kopien einer stärkeren Quelle gelten als Übersprechen. Gleichzeitige Töne derselben Höhe können auf mehreren Spuren erhalten bleiben. In der Begleitung verbindet die Analyse Unterbrechungen bis 40 ms, wenn der Ton hörbar weiterklingt und eine Stimme frei ist.

Die Zuordnung zu Kick, Snare und Hi-Hat ist eine Schätzung. Andere Becken können als Hi-Hat erscheinen. Überlagerte Schläge, schnelle Wirbel und sehr kurze Ausklänge am Dateiende sind schwierig. Auch das Trennen eines echten Gleichklangs von Übersprechen ist bei ähnlichen Signalen unsicher.

### Was die Bereinigung verändert

Die zusätzliche Prüfung betrifft ausschließlich die Begleitung auf MIDI-Kanal 3. Sie findet nach der Prüfung auf Übersprechen statt. Gesang, Bass, Schlagzeug und die Einzelspur-Exporte bleiben unverändert.

- Ein **möglicher Oberton** von bis zu 240 ms kann entfallen, wenn seine Frequenz zum zweiten bis sechsten Teilton einer gehaltenen Note passt. Der Bezugston muss mindestens 8 dB stärker sein und mindestens drei Viertel des kurzen Tons überdecken. Ein klarer eigener Anschlag oder eine deutlich andere Stereoposition spricht für eine eigene Stimme.
- Bei mehreren länger klingenden Stimmen prüft das Programm **kurze Fragmente** von bis zu 180 ms. Ein vorübergehender Halbtonabstand zu einer stärkeren Stimme oder eine besonders leise Note im Akkord reicht nur bei geringem Pegelanstieg für eine Entfernung aus. Das Programm gibt keine Tonart oder Akkordfolge vor.
- Für **gehaltene Noten** prüft die Analyse erneut, ob gleich hohe Abschnitte über Lücken bis 60 ms zusammengehören. Sie misst den Pegel alle 10 ms in der Lücke und vergleicht die Stereoposition. Bei einer deutlichen Pause, einem neuen Anschlag oder sechs belegten Stimmen bleiben die Abschnitte getrennt.

Ein leise gespielter Akkordton kann trotzdem wie ein Oberton wirken. Vergleiche bei Unsicherheit beide Exporte mit derselben Instrumentierung. Die Dateivorschläge enden auf `.alle-spuren` und `.alle-spuren-1e`. Im Modus **Alle Spuren · wie 1e** bleiben die früheren Prüfungen auf Übersprechen und kurze Unterbrechungen aktiv.

### Modell und Grenzen

Die Einrichtung legt uv, eine eigene Python-3.12-Umgebung, PyTorch und TorchAudio 2.8 für CPU sowie [Hybrid Demucs](https://docs.pytorch.org/audio/2.8.0/tutorials/hybrid_demucs_tutorial.html) unter `.ki` im Projekt ab. Die Pakete und Modellgewichte werden unter anderem von PyPI, GitHub und PyTorch bezogen. Nach erfolgreicher Einrichtung stehen sie lokal bereit. Die WAV-Datei wird nicht hochgeladen. Bei Installationsfehlern zeigt `KI-einrichten.cmd` die vollständige Meldung an.

Das Modell `HDEMUCS_HIGH_MUSDB_PLUS` schätzt vier Instrumentengruppen. Gitarre, Klavier und Synthesizer können in derselben Begleitspur liegen. Übersprechen und Artefakte sind möglich, besonders bei elektronischer Musik oder ungewöhnlichen Klangfarben. Ein erfolgreicher Modelltest bestätigt die Verarbeitung und das Dateiformat, nicht die Qualität bei einer konkreten Aufnahme.

## MIDI-Export

Beide Gesamtansichten schreiben eine Standard-MIDI-Datei vom Typ 1 mit einer Tempospur und vier benannten Instrumentenspuren. Leere Spuren bleiben erhalten. Die General-MIDI-Klänge sind Vorgaben für die Wiedergabe. Du kannst sie im Sequenzer ändern.

| Spur | MIDI-Kanal | Wiedergabe |
| --- | --- | --- |
| Gesang | 1 | Voice Oohs |
| Bass | 2 | Electric Bass (finger) |
| Begleitung | 3 | Electric Piano 1 |
| Schlagzeug | 10 | Kick (36), Snare (38), geschlossene Hi-Hat (42) |

Für die drei tonalen Spuren verwendet der Export eine gemeinsame Pegelskala für die Anschlagstärke. Beim Schlagzeug richtet sich die Dynamik nach dem jeweils stärksten Schlag derselben Art. Die Schlaglängen sind als kurze MIDI-Impulse vorgegeben.

**Einzelaufnahmen** bleiben beim bisherigen Typ 0 auf Kanal 1 ohne Instrumentenwahl. Mehrstimmig richtet sich die Anschlagstärke nach dem Pegel relativ zum lautesten Ton. Einstimmig ist sie konstant 96.

Beide Formate verwenden 480 Ticks pro Viertelnote und 120 BPM als feste Zeitbasis. Es gibt keine Tempoerkennung und keine Quantisierung auf ein Taktraster. Start, Ende, Pausen und die Gesamtdauer bleiben bis auf die Tick-Rundung erhalten. Die Tonhöhen werden auf den nächsten Halbton gerundet. Cent-Abweichungen stehen in der CSV. Es gibt keine Pitch-Bends.

## So liest du die Tabelle

| Spalte | Bedeutung |
| --- | --- |
| Start, Ende, Dauer | Sekunden ab Beginn der WAV-Datei, einschließlich vorausgehender Stille |
| Note, MIDI | Nächster gleichstufiger Halbton bei A4 = 440 Hz. C4 = 60. Das internationale B entspricht dem deutschen H. |
| Hz | Geschätzte Grundfrequenz des Tons |
| Cent | Abweichung vom angezeigten Halbton. Positive Werte liegen darüber. 100 Cent ergeben einen Halbton. |
| dBFS (mehrstimmig) | Geschätzter Spitzenpegel der erkannten Spektrallinie bezogen auf digitale Vollaussteuerung |
| Periodizität (einstimmig) | Regelmäßigkeit des Signals. Ein hoher Wert ist keine Garantie für eine korrekte Note. |

CSV-Dateien verwenden UTF-8 mit BOM, Semikolon als Feldtrenner und Dezimalkomma. Bei Einzelaufnahmen enthält die letzte Spalte den Pegel in dBFS oder die Periodizität von 0 bis 1. Beide Gesamtansichten ergänzen Spur, MIDI-Kanal und Anschlagstärke (`Velocity`). Die Felder für Frequenz und Cent bleiben beim Schlagzeug leer. Die Nummer 38 ist auf Kanal 10 eine Snare, auf einem Melodiekanal ein D2.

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
.\bin\WAV2SID65-CLI.exe --multi "D:\Audio\Lied.spuren" "D:\Audio\Lied.mid"
.\bin\WAV2SID65-CLI.exe --multi-raw "D:\Audio\Lied.spuren" "D:\Audio\Lied-1e.mid"
.\bin\WAV2SID65-CLI.exe --multi "D:\Audio\Lied.wav" "D:\Audio\Lied.csv"
```

Eine einzelne Aufnahme analysiert die CLI ohne `--poly` einstimmig. Die Endung `.mid` oder `.midi` wählt den MIDI-Export. Sonst wird CSV geschrieben, ohne Ausgabepfad direkt auf die Standardausgabe. Statusmeldungen gehen an den Fehlerkanal. Rückgabewert 0 bedeutet Erfolg, auch bei Stille mit leerer Notenliste. 1 kennzeichnet einen Verarbeitungsfehler und 2 ungültige Argumente.

Mit `--separate` ist der optionale zweite Pfad der neu anzulegende Spurordner. Die CLI schreibt dessen Pfad auf die Standardausgabe und Fortschrittsmeldungen auf den Fehlerkanal. Strg+C fordert einen Abbruch an.

Die Option `--multi` bereinigt die Begleitung. `--multi-raw` behält das Ergebnis aus Stage 1e bei. Für beide Varianten gibst du einen vorhandenen Spurordner oder die ursprüngliche WAV-Datei mit passendem Nachbarordner `.spuren` an. Es wird keine neue Trennung gestartet. Verwende als Ausgabe `.mid`, `.midi` oder `.csv`. Ohne Ausgabepfad erscheint die gemeinsame CSV auf der Standardausgabe.

Stage 1f prüft mit `.\build.cmd test` unter anderem kurze Obertöne, leise Anschläge nach Pausen, Durchgangstöne, Stereotrennung, den Vergleichsmodus, Übersprechen, unabhängige gleich hohe Töne, kurze Aussetzer, Schlagzeugerkennung, unterschiedliche Spurlängen, CSV und die einzelnen MIDI-Ereignisse einschließlich leerer Spuren und erneuter Anschläge. Der Integrationstest `.\.ki\env\Scripts\python.exe -X utf8 tests\test_model.py` führt nach der KI-Einrichtung eine Testmischung durch Trennung und MIDI-Export.

Stage 1d prüft erneut angeschlagene Basstöne, kurze Pausen, Tremolo, echte Oktavwechsel und kurze Oktavfehler. Weitere Tests kombinieren ausgeprägte Obertöne mit leisen, versetzten oder räumlich getrennten Akkordtönen. Sie laufen mit `.\build.cmd test` ohne KI oder externe Aufnahmen.

Stage 1c ergänzt Prüfungen der Spurausgabe und Fehlerbehandlung. Nach der Einrichtung kannst du die Tests der Überblendungen mit `.\.ki\env\Scripts\python.exe tests\test_separation.py` und den Modelltest mit `.\.ki\env\Scripts\python.exe -I -X utf8 ai\separate.py --check` wiederholen.

Stage 1b prüft unter anderem Dreiklänge bei acht Abtastraten, sechs gleichzeitige Töne, leise Akkordtöne, Überlappungen, erneute Anschläge und die Struktur und Zeitpositionen der exportierten MIDI-Ereignisse.

Der Testlauf erzeugt temporäre Prüfsignale, darunter alle 61 Halbtöne von A1 bis A6 bei acht Abtastraten. Er prüft auch PCM- und Float-Formate, gegenphasiges Stereo, Obertöne, Vibrato, Verstimmung, Pausen, direkte Tonwechsel, Stille, Rauschen, ungültige Dateien und den Schutz vorhandener Dateien. Die synthetischen Tests messen keine allgemeine Trefferquote für echte Musikaufnahmen.

## Aufbau

- `src/Separation.cs` startet und überwacht den lokalen Python-Prozess und prüft die vier Ausgabedateien. `ai/separate.py` liest die ursprünglichen Audiodaten, resampelt fortlaufend auf 44,1 kHz und verarbeitet acht Sekunden pro Modellaufruf mit einer Sekunde Überblendung.

- `src/Wave.cs` liest WAV-Blöcke und reduziert die Abtastrate für die Analyse durch Mittelung kleiner Samplegruppen.
- `src/Pitch.cs` schätzt die Grundfrequenz mit einer Variante des YIN-Verfahrens. Die Analyse vergleicht 24-ms-Fenster bei verschiedenen Zeitverschiebungen und verfeinert das Minimum durch quadratische Interpolation. Der Pegelfilter liegt bei −60 dBFS RMS ohne Gleichanteil. Mindestens sechs passende Frames bilden eine Note. Bei einer Lücke prüft die Analyse den Pegelverlauf in 5-ms-Schritten. Ohne erneuten Anschlag kann sie bis zu 20 ms überbrücken. Kurze Sprünge um genau eine Oktave nach oben dürfen bis zu 50 ms dauern, wenn auf beiden Seiten mindestens 30 ms derselben Tonhöhe liegen.
- `src/PolyPitch.cs` analysiert überlappende Hann-Fenster von 180 ms mit einer 4096-Punkt-FFT. Die Erkennung prüft auch leise Grundtöne unter kräftigen geraden und ungeraden Teiltönen. Sie verfolgt die spektralen Maxima zeitlich, bevor sie bis zu sechs Stimmen auswählt. Bei ähnlich starken Kandidaten haben bereits klingende Töne einen kleinen Vorrang.
- `src/Arrangement.cs` verbindet die vier Einzelanalysen, prüft Übersprechen und exportiert die gemeinsame Tabelle. `src/Drums.cs` wertet Pegelanstieg und Abklingen in drei Frequenzbändern in Schritten von 5 ms aus.
- `src/Accompaniment.cs` prüft kurze Begleittöne im Kontext länger klingender Stimmen und untersucht die Lücken zwischen gleich hohen Noten.
- `src/Analysis.cs` stellt die gemeinsame Notenliste und den CSV-Export bereit. `src/Midi.cs` schreibt Standard-MIDI-Dateien. `src/Window.cs` und `src/Cli.cs` greifen auf dieselbe Analyse zu.
- `tests/Tests.cs` enthält die automatisierten Prüfungen.

## Lizenz

GNU GPL v3, siehe [LICENSE](LICENSE).
