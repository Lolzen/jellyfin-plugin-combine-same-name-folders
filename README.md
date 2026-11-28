# Combine Same-Name Folders – Jellyfin-Plugin

Führt **gleichnamige Ordner aus mehreren Pfaden** (z. B. von mehreren Festplatten) zu **einem** Ordnerbaum zusammen, auf allen Ebenen.

```
HDD1/data/Anime/Naruto/Season 1/E01.mkv        merged/Anime/Naruto/Season 1/E01.mkv
HDD1/data/Hundevideos/…                  ──►   merged/Anime/Naruto/Season 1/E02.mkv
HDD2/data/Anime/Naruto/Season 1/E02.mkv        merged/Anime/One Piece/…
HDD2/data/Anime/One Piece/…                    merged/Anime/Bleach/…
HDD3/data/Anime/Bleach/…                       merged/Hundevideos/…
HDD3/data/YT/…                                 merged/YT/…
```

In der Bibliothek stehen danach nur noch drei Ordner (**Anime**, **Hundevideos**, **YT**). **Anime** enthält die Inhalte aller drei Platten, und auch „Naruto“, das auf zwei Platten liegt, ist nur noch einmal vorhanden.

## Wie es funktioniert

Das Plugin baut einen **Zielordner** aus echten Ordnern und **Symlinks** auf:

| Situation in den Quellen                     | Im Zielordner                                |
|----------------------------------------------|----------------------------------------------|
| Ordner existiert auf mehreren Platten        | echter Ordner, Inhalt wird rekursiv gemergt  |
| Ordner existiert nur auf einer Platte        | ein Symlink auf den ganzen Ordner (optional) |
| Datei                                        | Symlink auf die Datei                        |
| gleiche Datei auf mehreren Platten           | erste Quelle in der Liste gewinnt (Konflikt) |

Die Jellyfin-Bibliothek zeigt dann auf den Zielordner. Für Jellyfin ist das ein ganz normaler Ordnerbaum. Deshalb funktioniert es mit **allen Bibliothekstypen** (Filme, Serien, gemischt …), und die Serien-/Filmerkennung arbeitet wie gewohnt.

Aktualisiert wird der Zielordner
- beim Jellyfin-Start und alle 6 Stunden (geplante Aufgabe „Gleichnamige Ordner zusammenführen“, Intervall anpassbar),
- automatisch bei Änderungen in den Quellen (Dateiüberwachung, mit Wartezeit),
- per Knopfdruck auf der Plugin-Seite.

Nach Änderungen startet das Plugin einen Bibliotheks-Scan.

### Sicherheit

- In den **Quellen wird nie etwas verändert**.
- Im Zielordner löscht das Plugin **ausschließlich Symlinks und leere Ordner**. Echte Dateien, die z. B. Jellyfin dort als NFO oder Artwork ablegt, bleiben erhalten.
- Fehlt eine Quelle oder ist sie leer (Platte nicht eingehängt), wird die Gruppe **übersprungen** (Standard). So verschwinden nicht plötzlich alle Einträge aus der Bibliothek.
- Die **Vorschau** zeigt, was passieren würde, ohne etwas zu ändern.

## Installation

1. In Jellyfin: **Dashboard → Plugins → Repositories → +**
   - Name: `Combine Same-Name Folders`
   - URL: `https://raw.githubusercontent.com/Lolzen/jellyfin-plugin-combine-same-name-folders/main/manifest.json`
2. **Katalog** → „Combine Same-Name Folders“ installieren → Jellyfin neu starten.

Voraussetzung: Jellyfin **12.4** oder neuer.

## Einrichtung

1. **Dashboard → Plugins → Combine Same-Name Folders**
2. Gruppe anlegen, entweder über „Gruppe aus bestehender Bibliothek anlegen“ (übernimmt deren Ordner) oder leer:
   - **Quellordner**, einer pro Zeile, z. B.
     ```
     /share/HDD1/data
     /share/HDD2/data
     /share/HDD3/data
     ```
   - **Zielordner**, z. B. `/share/HDD1/merged`. Er muss für Jellyfin beschreibbar sein und darf **nicht** innerhalb einer Quelle liegen.
3. **Speichern** → **Vorschau** → **Jetzt zusammenführen**
4. In der Bibliothek die alten Quellordner entfernen und **stattdessen den Zielordner** eintragen.

> **Hinweis zum Umstellen:** Weil sich die Dateipfade ändern, erkennt Jellyfin die Einträge beim ersten Scan neu. Bei Filmen und Serien mit Metadaten (TMDb/TVDb-IDs) bleibt der Gesehen-Status normalerweise erhalten. Bei Heimvideos ohne Metadaten kann er verloren gehen.

### QNAP (native Installation per QPKG)

- Trage die Pfade genau so ein, wie sie in den Jellyfin-Bibliothekseinstellungen stehen. Am einfachsten geht das mit „Gruppe aus bestehender Bibliothek anlegen“.
- Freigaben wie `/share/Multimedia` sind auf QNAP oft Symlinks auf `/share/CACHEDEV1_DATA/Multimedia`. Das Plugin löst diese Links bei der Prüfung auf und erkennt so auch, wenn der Zielordner über einen Umweg doch in einer Quelle liegt.
- Als Zielordner eignet sich ein eigener Ordner **neben** den Quellen, z. B. `/share/CACHEDEV1_DATA/merged` oder eine neue Freigabe „Merged“. Er braucht kaum Platz, weil er nur Links enthält.

### Docker

Das Plugin legt Symlinks mit **absoluten Pfaden so an, wie Jellyfin sie sieht**. Läuft Jellyfin in einem Container, müssen alle Quellen und der Zielordner im Container eingebunden sein, und die Pfade müssen genau so eingetragen werden, wie sie **im Container** heißen. Wer außerhalb von Jellyfin (z. B. per SMB) in den Zielordner schaut, sieht deshalb unter Umständen „kaputte“ Links. Für Jellyfin spielt das keine Rolle.

Bei sehr großen Bibliotheken kann das Linux-Limit für Dateiüberwachungen (`fs.inotify.max_user_watches`) erreicht werden. Das Plugin meldet das im Log und verlässt sich dann auf die geplante Aufgabe.

## Optionen

| Option | Standard | Bedeutung |
|---|---|---|
| Ordner, die nur in einer Quelle existieren, als Ganzes verlinken | an | weniger Symlinks, schneller. Aus: jeder Ordner wird nachgebaut, nur Dateien werden verlinkt |
| `.ignore`-Dateien beachten | an | Ein Ordner mit **leerer** `.ignore` wird nicht übernommen (wie in Jellyfin). Liegt der gleiche Ordner auf einer anderen Platte, bleibt dessen Inhalt sichtbar. Eine `.ignore` mit Mustern wird mit verlinkt und von Jellyfin ausgewertet |
| Groß-/Kleinschreibung ignorieren | aus | „Anime“ und „anime“ gelten als gleich (Schreibweise der ersten Quelle wird verwendet) |
| Gruppe überspringen, wenn eine Quelle fehlt/leer ist | an | Schutz bei nicht eingehängten Platten |
| Quellordner überwachen | an | Änderungen werden automatisch übernommen |
| Wartezeit nach Änderung | 60 s | sammelt mehrere Änderungen zu einem Durchlauf |
| Bibliotheks-Scan nach Änderungen | an | |
| Ignorierte Namen | QNAP-/Synology-Systemordner u. a. | Platzhalter `*` und `?` |

## Entwicklung

```bash
dotnet test
dotnet publish src/Jellyfin.Plugin.CombineSameNameFolders -c Release -o publish
```

Für einen manuellen Test kopiert man `publish/Jellyfin.Plugin.CombineSameNameFolders.dll` nach `<jellyfin-data>/plugins/CombineSameNameFolders_1.0.0.0/` und startet Jellyfin neu.

### Release (Plugin-Repository aktualisieren)

Auf GitHub unter **Actions → Release → Run workflow** eine Version eingeben (z. B. `1.0.0`). Der Workflow
1. baut und testet das Plugin,
2. erstellt das GitHub-Release `v1.0.0` mit der ZIP-Datei,
3. trägt die Version samt MD5-Prüfsumme in `manifest.json` ein und committet sie.

Danach bietet Jellyfin das Update über die Repository-URL an.
