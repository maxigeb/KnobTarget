# KnobTarget

**Das Lautstärkerad deiner Tastatur steuert ein einzelnes Programm statt den ganzen PC.**

Mach Spotify leiser, ohne dass dein Spiel leiser wird, oder schalte YouTube stumm, ohne das Vollbild zu verlassen. Du wählst das Programm in einem kleinen Fenster aus, danach wirken Lautstärkerad und Mute-Taste nur noch darauf.

[**Download für Windows**](../../releases/latest) · kostenlos · Open Source · ohne Installation · [English](README.md)

<img src="docs/screenshot-de.png" width="310" alt="KnobTarget-Fenster mit Programmliste, Lautstärken und dem Programm, das das Lautstärkerad steuert">

## Bedienung

| Aktion | Wirkung |
|---|---|
| Programm anklicken | Rad und Mute-Taste steuern dieses Programm |
| Rad drehen / Mute drücken | ändert nur das gewählte Programm |
| <kbd>Strg</kbd> + Rad | wählt das nächste Programm |
| Regler ziehen, Lautsprecher anklicken | ändert andere Programme direkt |
| Auge anklicken | verschiebt ein Programm nach *Versteckt* und zurück |

Lautstärke pro Raste, Wechselgeschwindigkeit, Overlay, Sprache, „Immer im Vordergrund“ und „Mit Windows starten“ findest du im Menü ☰.

## Welche Tastaturen funktionieren?

Alle, deren Rad oder Tasten die normalen Lautstärkesignale von Windows senden, unabhängig vom Hersteller. Getestet mit der Logitech G PRO X TKL Rapid. Läuft es mit deiner? [Schreib uns](../../issues/new/choose).

## Häufige Fragen

**Das Rad ändert weiter die Gesamtlautstärke.** Schalte ☰ → *Alternative Rad-Erkennung* ein.

**Ich sehe das Overlay im Spiel nicht.** Echtes exklusives Vollbild verdeckt alle anderen Fenster. Nutze den Modus „Randlos“ oder probier ☰ → *Overlay im Spiel* → *Auch im exklusiven Vollbild versuchen*.

**Was macht der Spielmodus?** Manche Spiele blockieren globale Tasten. KnobTarget bemerkt im Vollbild dann, dass sich die Gesamtlautstärke geändert hat, setzt sie zurück und ändert stattdessen das gewählte Programm. Tasten fängt es dafür nicht ab. Steht die Gesamtlautstärke auf 100 %, wird sie im Spiel auf 96 % gesenkt und danach wiederhergestellt.

**YouTube und Netflix sind ein einziger Eintrag.** Windows behandelt alle Tabs eines Browsers als ein Programm. Mit zwei verschiedenen Browsern kannst du sie getrennt regeln.

**Windows warnt beim ersten Start.** Die Datei ist nicht signiert. Du kannst den Quellcode prüfen und das Programm mit `build.cmd` selbst bauen.

**Und Anti-Cheat?** KnobTarget greift nicht in Spiele ein und nutzt normalerweise nur Windows-Tastenkürzel. Die alternative Erkennung fängt die drei Lautstärketasten früher ab, was manche Systeme kritischer sehen können. Eine Garantie für einzelne Spiele gibt es nicht.

## Lizenz

[MIT](LICENSE). Unabhängiges Projekt ohne Verbindung zu den genannten Firmen.
