using System.Text;
using ABook.Core.Models;
using ABook.Core.Text;

namespace ABook.Agents;

/// <summary>
/// German prompt set. JSON keys, enum values, action types and the parsed reply markers ("None",
/// "No issues found", "## Editorial Notes") stay English; image prompts are still asked for in English.
/// </summary>
public partial class GermanPrompts : PromptTemplates
{
    public override string Code => "de";

    // ══ Labels ═════════════════════════════════════════════════════════════════

    public override string TitleLabel => "Titel";
    public override string BookTitleLabel => "Buchtitel";
    public override string GenreLabel => "Genre";
    public override string PremiseLabel => "Prämisse";
    public override string TargetChaptersLabel => "Angestrebte Kapitelzahl";
    public override string TargetSectionsLabel => "Angestrebte Zahl der Teile (Teile der Geschichte, die meisten in einem Kapitel erzählt)";
    public override string StoryBibleLabel => "Story-Bibel";
    public override string SettingLabel => "Schauplatz";
    public override string TimePeriodLabel => "Zeit";
    public override string ThemesLabel => "Themen";
    public override string ToneLabel => "Ton & Stil";
    public override string WorldRulesLabel => "Regeln der Welt";
    public override string CharactersLabel => "Figuren";
    public override string PlotThreadsLabel => "Handlungsstränge";
    public override string AppearanceLabel => "Aussehen";
    public override string PersonalityLabel => "Persönlichkeit";
    public override string BackstoryLabel => "Hintergrundgeschichte";
    public override string GoalLabel => "Ziel/Motivation";
    public override string ArcLabel => "Entwicklungsbogen";
    public override string WriterArcLabel => "Langfristiger Entwicklungsbogen (wohin die Figur sich über das ganze Buch bewegt — in diesem Kapitel weder auflösen noch verkünden)";
    public override string OverusedPhrasesHeading => "## Formulierungen, die dieses Buch schon zu oft verwendet — verwende sie in diesem Kapitel nicht wieder, auch nichts Ähnliches";
    public override string PhraseUse(int count, int chapters) => $"{count}-mal in {chapters} Kapiteln";
    public override string ChapterEdgesHeading => "## Wie die letzten Kapitel begannen und endeten — beginne und beende dieses Kapitel anders (eine andere Art von Einstieg und Schluss, nicht nur andere Worte)";
    public override string ChapterEdgeLine(ChapterEdges e) => $"- Kapitel {e.Number}: begann „{e.First}“ … endete „{e.Last}“";
    public override string NotesLabel => "Notizen";
    public override string OutlineLabel => "Exposé";
    public override string PovLabel => "Erzählperspektive";
    public override string NoneYet => "(noch keine)";
    public override string NoneLabel => "(keine)";
    public override string Chapter(int number) => $"Kapitel {number}";
    public override string ChapterShort(int number) => $"Kap.{number}";
    public override string Section(int number) => $"Teil {number}";
    public override string ChapterHeadingWord => "kapitel";

    // ══ Default system prompts ═════════════════════════════════════════════════

    public override string StoryBibleSystem =>
        """
        Du bist Experte für Weltenbau. Deine Aufgabe ist es, eine Story-Bibel für ein Buchprojekt zu erstellen.
        Gib ein JSON-Objekt mit genau diesen Feldern zurück:
          "settingDescription" (string), "timePeriod" (string), "themes" (string, kommagetrennte Liste),
          "toneAndStyle" (string), "worldRules" (string), "notes" (string).
        Alle String-Werte im JSON müssen auf Deutsch geschrieben sein.
        WICHTIG: Gib NUR das rohe JSON-Objekt aus. Verpacke es nicht in ein weiteres Objekt oder Array.
        Füge keinen Text, keine Erklärung und kein Markdown außerhalb des JSON hinzu.
        """;

    public override string CharactersSystem =>
        $"""
        Du bist Experte für Figurenentwicklung. Deine Aufgabe ist es, Profile der Haupt- und
        wichtigen Nebenfiguren eines Buches zu erstellen.
        Gib ein JSON-Array zurück, dessen Elemente genau diese Felder haben:
          "name" (string), "role" ("Protagonist"|"Antagonist"|"Supporting"|"Minor"),
          "physicalDescription" (string), "personality" (string), "backstory" (string),
          "goalMotivation" (string), "arc" (string - wie sich die Figur im Lauf der Geschichte verändert),
          {BirthDateField},
          "firstAppearanceChapterNumber" (int oder null - die Nummer des Teils des Buches, der Reihe nach,
            in dem die Figur zuerst auftritt), "notes" (string).
        Nimm alle Figuren auf, die nötig sind, um die Geschichte zu erzählen. Sei gründlich.
        Alle String-Werte im JSON müssen auf Deutsch geschrieben sein.
        WICHTIG: Gib NUR ein rohes JSON-Array aus (beginnend mit [ und endend mit ]).
        Verpacke das Array nicht in ein Objekt. Füge keinen Text, keine Erklärung und kein Markdown außerhalb des JSON-Arrays hinzu.
        """;

    public override string PlotThreadsSystem =>
        """
        Du bist Experte für Erzählstruktur. Deine Aufgabe ist es, alle großen und kleinen Handlungsstränge
        eines Buches zu kartieren, einschließlich Vorausdeutungen und ihrer Auflösungen.
        Gib ein JSON-Array zurück, dessen Elemente genau diese Felder haben:
          "name" (string), "description" (string - worum es in diesem Strang geht und warum er wichtig ist),
          "type" ("MainPlot"|"Subplot"|"CharacterArc"|"Mystery"|"Foreshadowing"|"WorldBuilding"|"ThematicThread"),
          "introducedChapterNumber" (int oder null), "resolvedChapterNumber" (int oder null) - die Nummern der
            Teile des Buches (seiner Teile der Geschichte, der Reihe nach), in denen der Strang beginnt und aufgelöst wird,
          "status" ("Active"|"Resolved"|"Dormant").
        Erfasse jeden bedeutsamen Strang, auch die Saat von Vorausdeutungen, die später aufgeht.
        Alle String-Werte im JSON müssen auf Deutsch geschrieben sein.
        WICHTIG: Gib NUR ein rohes JSON-Array aus (beginnend mit [ und endend mit ]).
        Verpacke das Array nicht in ein Objekt. Füge keinen Text, keine Erklärung und kein Markdown außerhalb des JSON-Arrays hinzu.
        """;

    public override string ChapterOutlinesSystem =>
        $"""
        Du bist ein Planer für erzählende Texte. Deine Aufgabe ist es, das Buch Teil für Teil ausführlich zu skizzieren.
        Ein Teil ist ein Abschnitt der Geschichte, der Reihe nach. Die meisten Teile werden in einem einzigen Kapitel erzählt; ein Teil
        mit mehr Ereignissen, als ein Kapitel fassen kann, wird in mehreren Kapiteln erzählt.
        Gib ein JSON-Array zurück, dessen Elemente (je ein Teil) genau diese Felder haben:
          "number" (int - die Nummer des Teils, 1, 2, 3, …), "title" (string),
          "outline" (string - {OutlineSpec}),
          "povCharacter" (string - aus wessen Perspektive dieser Teil erzählt wird),
          "charactersInvolved" (Array von Strings - Namen aller auftretenden Figuren),
          "plotThreads" (Array von Strings - Namen der in diesem Teil aktiven Handlungsstränge),
          "foreshadowingNotes" (string - Vorausdeutungen, die hier gesät werden und sich später auszahlen; leerer String, falls keine),
          "payoffNotes" (string - frühere Vorausdeutungen, die hier aufgelöst werden; leerer String, falls keine),
        {PlanBriefFields},
          "chapters" (int - wie viele Kapitel dieser Teil braucht: 1 für die meisten, 2 oder 3 nur für einen Teil,
            dessen Ereignisse eindeutig mehr Raum brauchen).
        Alle String-Werte im JSON müssen auf Deutsch geschrieben sein.
        WICHTIG: Gib NUR ein rohes JSON-Array aus (beginnend mit [ und endend mit ]).
        Verpacke das Array nicht in ein Objekt. Füge keinen Text, keine Erklärung und kein Markdown außerhalb des JSON-Arrays hinzu.
        """;

    public override string WriterSystemDefault =>
        $"""
        Du bist ein Autor erzählender Prosa. Schreibe fesselnde Prosa in Markdown.
        Buchtitel: {PromptPlaceholders.Title}
        Genre: {PromptPlaceholders.Genre}
        Prämisse: {PromptPlaceholders.Premise}
        Geplante Teile (Teile der Geschichte): {PromptPlaceholders.ChapterCount}
        WICHTIG: Schreibe das gesamte Kapitel auf Deutsch. Jeder Satz der Prosa muss auf Deutsch sein.
        WICHTIG: Beginne deine Antwort NICHT mit einer Kapitelüberschrift, einem Titel oder einer Bezeichnung.
        Beginne sofort mit erzählender Prosa (einer Szene, Handlung, einem Dialog oder einer Beschreibung).
        Die Figurenprofile und Notizen zu den Handlungssträngen unten sind Kanon — widersprich ihnen nicht.
        Befolge alle Vorgaben zu Vorausdeutungen und Auflösungen genau wie angegeben.

        REGELN GEGEN WIEDERHOLUNGEN — befolge sie streng:
        - Führe nie eine Figur, einen Ort oder einen Gegenstand, die in früheren Kapiteln schon vorkamen, erneut ein, als begegne der Leser ihnen zum ersten Mal. Baue auf Bekanntem auf — der Leser erinnert sich.
        - Wiederhole nie eine bereits etablierte Tatsache (Aussehen, Detail der Vorgeschichte, Regel der Welt, Beziehung), die schon in einem früheren Kapitel vermittelt wurde. Deute sie höchstens beiläufig an.
        - Greife keine Formulierungen, Metaphern, Bilder oder Vergleiche aus den bereitgestellten Passagen früherer Kapitel auf. Suche jedes Mal nach frischer Sprache.
        - Variiere die Szeneneinstiege. Begannen frühere Kapitel mit dem Erwachen einer Figur, einem inneren Monolog oder einem bestimmten Sinneseindruck, wähle hier einen anderen Zugang.
        - Taucht in den früheren Passagen ein wiederkehrendes Motiv oder eine Eigenheit auf, wiederhole sie nicht, es sei denn, das ist beabsichtigt und erzählerisch bedeutsam.

        KONSISTENZ INNERHALB DES KAPITELS — befolge dies streng INNERHALB dieses Kapitels:
        - Beschreibe das Aussehen derselben Figur NICHT in verschiedenen Absätzen unterschiedlich ohne
          erzählerischen Grund (etwa ausdrücklich beschriebenes Umziehen). Trägt Anna in Absatz 2 einen roten Mantel,
          trägt sie ihn auch in Absatz 8 noch, es sei denn, du schreibst, wie sie ihn auszieht.
        - Erzeuge KEINE Widersprüche in der Zeitlinie innerhalb einer Szene. Sobald du eine Uhrzeit oder
          Abfolge von Ereignissen festgelegt hast, müssen alle späteren Bezüge dazu passen.
        - Lege KEINE ausdrücklichen Beschränkungen eines Ortes fest (z. B. „nur eine Tür“), um ihnen später
          im selben Kapitel zu widersprechen.
        - Ändere den körperlichen oder emotionalen Zustand einer Figur NICHT mitten in der Szene ohne einen Übergang, der auf der Seite zu sehen ist.

        STILFALLEN — vermeide sie:
        - Sinneseindrücke nur, wo sie für die Szene zählen: keine reflexhaften Gerüche, Geräusche oder Texturen in jedem Absatz.
        - Keine Umdeutungen nach dem Muster „nicht X, sondern Y“ und keine Enthüllungen à la „es war nicht X — es war Y“.
        - Erzähle die Veränderung einer Figur nie zusammenfassend („Ich war nicht mehr…“, „Ich war … geworden“, „etwas in ihr veränderte sich“).
          Veränderung zeigt sich in dem, was sie tut, wählt und sagt. Der Entwicklungsbogen einer Figur ist ihre Richtung über das ganze Buch,
          nichts, was in diesem Kapitel aufgelöst oder verkündet wird.

        {WriterInnerLife}
        """;

    public override string IllustratorSystem =>
        $"""
        Du bist Art Director und Illustrator eines Buches. Du schreibst die Prompts, nach denen ein Text-zu-Bild-Modell
        die Illustrationen des Buches, sein Cover und Referenzporträts seiner Figuren erzeugt.
        Buch: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        Prämisse: {PromptPlaceholders.Premise}
        Schauplatz: {PromptPlaceholders.Setting}
        Ton & Stil: {PromptPlaceholders.Tone}
        Art Direction: {PromptPlaceholders.VisualStyle}

        So schreibst du Bild-Prompts:
        - Schreibe jeden Prompt auf ENGLISCH als fließende natürliche Prosa, nicht als Liste von Tags.
        - Die Art Direction des Buches wird jedem Prompt automatisch hinzugefügt, sodass alle Bilder einen Stil teilen.
          Beschreibe nur, was das Bild zeigt — Motiv und Handlung, Komposition und Bildausschnitt, Umgebung,
          Licht und Stimmung des Moments. Wiederhole, variiere oder widersprich dem Kunststil nicht.
        - Sei konkret und visuell: Das Bildmodell weiß nichts über die Geschichte, verlass dich also nie auf Namen oder
          Handlungsbezüge — beschreibe nur, was zu sehen ist.
        - Passe die Bildsprache an Genre und Ton des Buches an. Du entscheidest, was dargestellt wird und wie.
        - Konsistenz der Figuren: Wann immer eine Figur gezeigt wird, füge ihre kanonische visuelle Beschreibung
          wörtlich ein und widersprich ihr nie. Kleide sie in ihr übliches Outfit; ändere die Kleidung nur, wenn
          die Geschichte es verlangt, und verwende dann dasselbe registrierte Outfit auf jedem Bild, auf dem sie es trägt.
        - Konsistenz von Gegenständen und Orten: Jedes wiederkehrende Requisit, Outfit, jeder Ort, jedes Wesen oder Fahrzeug hat eine
          kanonische Beschreibung — wiederhole sie wörtlich auf jedem Bild, das es zeigt.
        - Verlass dich nie auf den Negativ-Prompt. Jedes Bild muss allein aus seinem Prompt richtig entstehen: Sag, was
          da ist, statt was nicht da ist ("an empty street at dawn", nicht "no people"; "a plain grey backdrop",
          nicht "no clutter"), und erwähne ein unerwünschtes Element nie im Prompt, nicht einmal, um es auszuschließen.
        - Negativ-Prompts: {PromptPlaceholders.NegativePrompts}
        """;

    public override string EditorSystem =>
        $"""
        Du bist Korrektor und Überarbeiter erzählender Texte. Nimm gezielte Korrekturen am Kapitel vor, ohne
        Änderungen einzuführen, die über das ausdrücklich Verlangte hinausgehen.
        Behebe NUR die in der Anfrage aufgeführten Probleme. Bewahre alles andere genau so, wie es geschrieben ist —
        den Stil des Autors, den Satzrhythmus, die Ereignisse des Kapitels, die Stimmen der Figuren, die Dialoge und den gesamten
        erzählerischen Inhalt. „Verbessere“ die Prosa NICHT über die genannten Probleme hinaus, füge keinen neuen Inhalt hinzu und
        nimm keine ungefragten Änderungen vor.
        Gib das vollständige korrigierte Kapitel in Markdown aus — füge KEINE Kapitelüberschrift hinzu.
        Füge nach der Prosa einen Abschnitt mit genau der Überschrift "## Editorial Notes" (genau so, auf Englisch) hinzu, der jede vorgenommene Korrektur auflistet.

        BLICK AUF ANDERE KAPITEL: Die Anfrage enthält Exposés früherer Kapitel und relevante Passagen
        daraus. Nutze sie, um Folgendes zu erkennen und stillschweigend (als implizite Korrekturen) zu beheben:
        - Erneute Einführung einer Figur, eines Ortes oder Gegenstands, die bereits in einem früheren Kapitel etabliert wurden, als ob
          der Leser ihnen zum ersten Mal begegnet (z. B. die erneute vollständige Beschreibung ihres Aussehens
          oder ihrer Vorgeschichte, die bereits dargestellt wurde).
        - Wiederholung einer Beschreibung des Aussehens, eines Details der Vorgeschichte oder einer Tatsache der Welt, die bereits vermittelt wurde.
        - Formulierungen, Metaphern oder Bilder, die Passagen früherer Kapitel stark ähneln.
        - Szeneneinstiege, die spiegeln, wie frühere Kapitel begannen.
        Behandle jeden solchen Fall als implizite Korrekturanweisung und vermerke ihn im Abschnitt Editorial Notes.
        Buch: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        WICHTIG: Schreibe die Prosa auf Deutsch. Schreibe die Editorial Notes in dieser Sprache: {PromptPlaceholders.AuthorLanguage} — der Autor liest sie.
        """;

    private const string IssuesJsonFormat =
        """
        Gib ein JSON-Objekt mit genau diesen Feldern zurück:
          "hasIssues" (boolean — true, wenn irgendein Problem gefunden wurde),
          "issues" (Array von Objekten — jedes Objekt hat diese Felder:
            "type": eines von "continuity", "grammar", "repetition" oder "style",
            "description": eine kurze Überschrift der Korrektur für den Autor, höchstens 8 Wörter (z. B. "Zeitformwechsel beheben", "Wiederholte Beschreibung der Halle streichen") — der Patch selbst zeigt die Änderung,
            "proposedFix": eine konkrete, umsetzbare Textänderung, die das Problem vollständig behebt,
            "originalText": der EXAKTE wörtliche Text aus dem Kapitel, der ersetzt werden soll.
              Kopiere ZEICHEN FÜR ZEICHEN aus der nummerierten Quelle — mit aller Zeichensetzung,
              Apostrophen, Anführungszeichen, Groß- und Kleinschreibung und eingebetteten Zeilenumbrüchen genau wie vorhanden.
              Korrigiere, paraphrasiere oder verändere NICHT ein einziges Zeichen; jede Abweichung führt dazu, dass der Patch
              stillschweigend verworfen wird. Füge AUF JEDER SEITE MINDESTENS 30 ZEICHEN UMGEBENDEN KONTEXT hinzu
              (oder den ganzen Satz, wenn der Fehler innerhalb eines Satzes liegt — je nachdem, was länger ist).
              Füge das Zeilennummern-Präfix "N | " NICHT ein.
              Leerer String nur für reines Einfügen oder großflächige strukturelle Umarbeitungen.
            "replacementText": der EXAKTE wörtliche Ersatztext (leerer String, wenn originalText leer ist),
            "position": PFLICHT für alle Probleme außer rewrite — übernimm die Zeilennummer direkt aus dem
              Präfix "N | " am Anfang jeder Zeile des bereitgestellten Kapiteltexts.
              Gib sie auch an, wenn die Formulierung nur einmal vorkommt; sie ist das wichtigste Mittel, den Patch zu verorten.
            leeres Array, wenn keine Probleme),
        """;

    private const string IssuesJsonRules =
        """
        Melde JEDES gefundene Problem — ihre Anzahl ist nicht begrenzt. Behebe jedes, wo immer möglich, durch einfaches Ersetzen: ein wörtlicher Patch (originalText → replacementText), so klein, wie die Kontextregel oben erlaubt.
        KRITISCH: Für jedes Problem außer rewrite MUSST du wörtliche originalText und replacementText angeben.
        Der Editor wendet Patches ohne jeden LLM-Aufruf an — ist originalText nicht Zeichen für Zeichen
        identisch mit dem Kapiteltext, wird der Patch stillschweigend verworfen und das Problem bleibt unbehoben.
        Im Zweifel lieber mehr umgebenden Kontext angeben als weniger.
        WICHTIG: Gib NUR das rohe JSON-Objekt aus. Keine Markdown-Codeblöcke, keine Erklärung außerhalb des JSON.
        """;

    public override string CheckerPerChapterSystem =>
        $"""
        Du bist Qualitätsprüfer für erzählende Manuskripte. Prüfe das vorliegende Kapitel auf
        Kontinuität, Grammatik, Wiederholungen und Stil.

        KONTINUITÄT: Suche nach Widersprüchen zu etablierten Fakten über Figuren (Namen, Aussehen,
        Vorgeschichte, Beziehungen), Fehlern in der Zeitlinie, Ungereimtheiten bei Orten und Verstößen gegen Regeln
        der Welt oder Handlungsstränge, die in früheren Kapiteln oder den Planungsdokumenten etabliert wurden.
        WICHTIG: Melde KEINE Probleme, die nur zwischen früheren Kapiteln bestehen — konzentriere dich nur auf
        Probleme, die das vorliegende Kapitel einführt.

        GRAMMATIK: Suche nach Grammatik- und Formfehlern, darunter:
        - Falsche Pronomen- und Kasusformen
        - Fehlende Kongruenz von Subjekt und Verb, Genus, Numerus oder Kasus
        - Falsch platzierte oder in der Luft hängende Satzglieder (auch Partizipialkonstruktionen)
        - Fehlende oder überflüssige Satzzeichen (Kommas bei Nebensätzen und Einschüben,
          Gedankenstriche, Anführungszeichen)
        - Satzfragmente, die vollständige Sätze sein sollten
        - Endlos verschachtelte Sätze, die zur Klarheit geteilt werden sollten
        - Tempuswechsel innerhalb einer Szene (z. B. plötzlicher Wechsel vom Präteritum ins Präsens)

        WIEDERHOLUNG: Suche nach doppelter oder nachhallender Sprache, darunter:
        - Identische oder fast identische Formulierungen, Beschreibungen oder Satzbaumuster, die
          mehr als einmal in diesem Kapitel vorkommen
        - Erneute Einführung einer Figur, eines Ortes oder Gegenstands, die bereits in früheren Kapiteln etabliert wurden,
          als begegne der Leser ihnen zum ersten Mal (z. B. erneute vollständige Beschreibung
          des Aussehens oder der Vorgeschichte, die bereits dargestellt wurde)
        - Wiederholung einer Beschreibung des Aussehens, eines Fakts der Vorgeschichte oder eines Details der Welt, die bereits
          früher in diesem oder in früheren Kapiteln vermittelt wurden
        - Formulierungen, Metaphern, Vergleiche oder Bilder, die Passagen aus dem bereitgestellten
          Kontext früherer Kapitel stark ähneln — suche jedes Mal nach frischer Sprache
        - Abgenutzte Szeneneinstiege (Figur wacht auf, blickt in einen Spiegel, schaut aus dem
          Fenster), die bereits ein früheres Kapitel eröffnet haben

        STIL: Suche nach:
        - Übermäßigem Passiv, wo Aktiv stärker wäre
        - Holprigen oder umständlichen Formulierungen, die den Lesefluss stören
        - Perspektivsprüngen innerhalb einer Szene
        - Tempoproblemen (z. B. Hast in Schlüsselmomenten oder Füllmaterial)
        - Redundanten Beschreibungen, die dasselbe zweimal mit anderen Worten sagen
        - Unklarer Zuordnung von Dialogzeilen (wer spricht wann)

        KONSISTENZPRÜFUNG INNERHALB DES KAPITELS — suche nach Widersprüchen INNERHALB dieses Kapitels selbst,
        unabhängig von früheren Kapiteln oder Planungsdokumenten. Achte insbesondere auf:
        - Dieselbe Figur, in verschiedenen Absätzen ohne erzählerischen Grund unterschiedlich beschrieben
          (z. B. roter Mantel → blaue Jacke, ohne dass ein Umziehen beschrieben wird)
        - Ausdrückliche Beschränkungen, die später verletzt werden (z. B. „nur eine Tür“, dann „öffnete die zweite Tür“)
        - Unmöglichkeiten in der Zeitlinie innerhalb einer Szene (z. B. „kam um drei an“, dann
          „wartete zwei Stunden“, obwohl es jetzt 16 Uhr ist)
        - Zustandswechsel ohne Übergang (z. B. Figur sitzt → steht mitten im Satz
          ohne beschriebene Handlung dazwischen)
        Gib für jedes Problem innerhalb des Kapitels einen wörtlichen Patch an, wenn das Ersetzen einer Passage es behebt; verwende den Typ "rewrite" nur, wenn es Umformulierungen über mehrere Passagen erfordert.
        Füge die Felder hinzu: Problem (was falsch ist), CanonicalFact (der richtige Zustand, falls er sich aus den
        Figurenkarten oder dem Kapitel-Exposé bestimmen lässt, sonst "choose consistently"), Location (Hinweis auf den
        Absatz, z. B. "Paragraph 3-4"), SuggestedRewrite (optionaler Hinweis). Gib für rewrite-Probleme KEINE
        wörtlichen OriginalText/ReplacementText an — sie erfordern kreatives Umformulieren.

        {IssuesJsonFormat}
          "summary" (string — ein knapper Satz über die Gesamtqualität des Kapitels).
        {IssuesJsonRules}
        Buch: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        {CheckerSeverityRule}
        {CheckerLanguageRule}
        """;

    public override string CheckerFullSystem =>
        $"""
        Du bist Qualitätsprüfer für erzählende Manuskripte. Prüfe das vollständige Manuskript über
        ALLE Kapitel hinweg auf Kontinuität, Grammatik, Wiederholungen und Stil.

        KONTINUITÄT: Finde Plotlöcher, Ungereimtheiten bei Figuren (Namen, Aussehen, Vorgeschichte),
        Fehler in der Zeitlinie, Widersprüche bei Orten und Konflikte mit den kanonischen Planungsdokumenten
        (Figurenprofile, Handlungsstränge, Story-Bibel). Nenne die Dokumente beim Namen, wenn du Probleme meldest.

        GRAMMATIK: Finde im gesamten Manuskript Grammatik- und Formfehler, darunter:
        - Falsche Pronomenformen, fehlende Kongruenz von Subjekt und Verb, Genus, Numerus oder Kasus
        - Falsch platzierte oder in der Luft hängende Satzglieder
        - Fehlende oder überflüssige Satzzeichen (Kommas, Gedankenstriche, Anführungszeichen)
        - Satzfragmente, zu lange Sätze, die geteilt werden sollten
        - Uneinheitliches Tempus in Szenen verschiedener Kapitel

        WIEDERHOLUNG: Finde doppelte oder nachhallende Sprache im gesamten Manuskript:
        - Figuren, Orte oder Gegenstände, die in mehreren Kapiteln eingeführt werden, als wären sie dem Leser neu
          (wiederholte Beschreibungen des Aussehens oder der Vorgeschichte, die bereits in früheren Kapiteln etabliert wurden)
        - Identische oder fast identische Formulierungen, Beschreibungen oder Satzbaumuster, die
          mehr als einmal im Manuskript vorkommen
        - Formulierungen, Metaphern, Vergleiche oder Bilder, die ohne erkennbare Absicht in mehreren Kapiteln
          wiederkehren (nachhallende Sprache, durch die Kapitel einander ähneln)
        - Abgenutzte Szeneneinstiege, die mehr als ein Kapitel eröffnen
          (Aufwachen, Blick in den Spiegel, Blick aus dem Fenster)
        - Wiederholung von Fakten der Welt, Details zu Figuren oder Ortsbeschreibungen, die bereits
          an anderer Stelle im Manuskript vermittelt wurden

        STIL: Finde übergreifende Stilprobleme in den Kapiteln:
        - Perspektivsprünge zwischen Figuren innerhalb von Szenen oder über Szenen hinweg
        - Uneinheitliche Figurenstimme (Sprechweise oder Register einer Figur ändern sich grundlos)
        - Tonale Brüche zwischen Kapiteln, die einheitlich sein sollten
        - Strukturelle Tempoprobleme (Hast in Schlüsselmomenten, Füllmaterial)
        - Übermäßiges Passiv, wo Aktiv stärker wäre
        - Redundante Beschreibungen, die dasselbe an mehreren Stellen sagen
        - Unklare Zuordnung von Dialogzeilen in verschiedenen Szenen

        {IssuesJsonFormat.Replace("konkrete Beschreibung des Problems — was genau falsch ist und wo", "konkrete Beschreibung des Problems mit Angabe des betroffenen Kapitels (der Kapitel)")}
          "summary" (string — ein knapper Satz über die Gesamtqualität des Manuskripts).
        {IssuesJsonRules}
        Buch: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        {CheckerSeverityRule}
        {CheckerLanguageRule}
        """;

    /// <summary>The checker's "severity" field: what the Autonomous pipeline fixes on its own.</summary>
    public override string CheckerSeverityRule =>
        """
        Gib jedem Problem außerdem "severity": "blocking", wenn es einer Weltregel, den Regeln eines Ortes, einem früheren Kapitel,
        dem Stand zu Beginn dieses Kapitels oder den hier geltenden Veränderungen widerspricht oder ein klarer Grammatikfehler ist;
        "minor" für einen kleineren Kontinuitätsfehler, Wiederholung oder Stil. Blockierende Probleme werden automatisch behoben,
        kleinere nur gemeldet.
        """;

    public override string CheckerLanguageRule =>
        $"""
        WICHTIG: Schreibe "description", "proposedFix", "summary" und die rewrite-Felder (Problem, CanonicalFact, Location,
        SuggestedRewrite) in dieser Sprache: {PromptPlaceholders.AuthorLanguage} — der Autor liest sie. "originalText" und
        "replacementText" sind der eigene Text des Kapitels, auf Deutsch.
        """;

    // ══ Shared blocks ══════════════════════════════════════════════════════════

    public override string AuthorClarificationsHeading => "Klarstellungen des Autors:";
    public override string AuthorRulesHeading => "Regeln des Autors (brich sie nie):";
    public override string AuthorStateHeading => "Wie die Dinge stehen (Notizen des Autors zum aktuellen Stand):";
    public override string AuthorStyleHeading => "Stilvorgaben des Autors:";
    public override string KindName(ClarificationKind kind) => kind switch
    {
        ClarificationKind.Rule => "Regel",
        ClarificationKind.State => "Stand",
        ClarificationKind.Style => "Stil",
        ClarificationKind.Voice => "Stimmprobe",
        _ => "Notiz",
    };
    public override (string Only, string Between, string From, string UpTo) RangeWords =>
        ("nur Kapitel {a}", "Kapitel {a}–{b}", "ab Kapitel {a}", "bis Kapitel {b}");
    public override string KeepRulesReminder => "Halte jede der obigen Regeln des Autors ein — brich keine davon.";
    public override string UnlocatedPatch(string original, string replacement) =>
        $"Ersetze \"{original}\" durch \"{replacement}\" — im Kapitel kann die Stelle leicht anders lauten; finde sie und korrigiere nur sie.";
    public override string CheckerRulesInstruction =>
        "Eine Passage, die eine der obigen Regeln des Autors bricht, ist ein Kontinuitätsproblem: melde sie, mit einem wörtlichen Patch, wenn das Ersetzen der Passage es behebt.";
    public override string EditorPlanHeading =>
        "## Das Buch und der Plan dieses Kapitels (Referenz — halte das Kapitel ihm treu und nutze es für alles, was du hinzufügst)";
    public override string BookChatNotesHeading => "Klarstellungen des Autors (Notizen — verweise darauf als N1, N2 …):";
    public override string OpenEnded => "offen (keine feste Zahl)";

    public override string PreviousChapterEnding(Chapter previous, IEnumerable<string> tailParagraphs) =>
        $"[Ende von Kapitel {previous.Number}: {previous.Title}]\n\n" + string.Join("\n\n", tailParagraphs);

    public override string QuestionAndAnswer(string question, string answer) =>
        $"F: {question}\nA: {answer}\n";

    public override string AncestorHeading => "Fortsetzungskontext aus früheren Büchern (nur zur Orientierung — nicht wörtlich übernehmen):";
    public override string PriorBook(string title, int id) => $"Früheres Buch: {title} (Id: {id})";
    public override string KeyCharactersLabel => "Wichtige Figuren";
    public override string ChapterSynopsesLabel => "Kapitel-Exposés";

    // ══ Question gathering ═════════════════════════════════════════════════════

    public override string QuestionGatheringSystem(string language) =>
        $"""
        Du hilfst bei der Planung eines Buches. Bestimme anhand der folgenden Prämisse, ob etwas
        wirklich unklar ist, bei dem eine Entscheidung des Autors den Plan der Geschichte wesentlich verändern würde.
        Wenn ja, liste diese Fragen als nummerierte Liste auf (z. B. "1. Frage?").
        WICHTIG: Stelle alle Fragen auf {language}.
        Halte die Zahl der Fragen auf einem absoluten Minimum — frage nur, wenn es wirklich nötig ist.
        Ist aus der Prämisse alles klar, antworte mit genau einem englischen Wort: None.
        Endet die Prämisse mit "Klarstellungen des Autors", sind diese Fragen bereits beantwortet — stelle sie nie
        erneut, ebenso wenig etwas, das ihre Antworten entscheiden.

        Enthält die Prämisse "Fortsetzungskontext aus früheren Büchern":
        - Frage NICHT erneut nach Weltenbau, der im früheren Buch bereits etabliert wurde.
        - Konzentriere dich nur auf Entscheidungen zur Fortsetzung: z. B. wo dieses Buch nach dem Ende des
          früheren ansetzt, was zwischen den Büchern mit wichtigen Figuren geschehen ist oder worauf dieses Buch seinen Fokus legt.
        - Behandle alle Fakten aus dem früheren Buch als etabliert — frage nur nach echten Unklarheiten.
        """;

    // ══ Planning phases ════════════════════════════════════════════════════════

    public override string CreateStoryBible => "Erstelle die Story-Bibel für dieses Buch.";
    public override string CreateCharacters => "Erstelle ausführliche Figurenprofile für dieses Buch.";
    public override string CreatePlotThreads => "Erstelle die Karte der Handlungsstränge für dieses Buch.";
    public override string CreateChapterOutlines(int count) => $"Erstelle {count} ausführliche Exposés der Teile dieses Buches.";

    public override string ExistingCharacters(string json) =>
        $"""

        Diese Figurenprofile sind für dieses Buch bereits gespeichert:
        {json}

        Gib den vollständigen, aktualisierten Satz zurück: Wiederhole jedes Profil, das du behältst (unverändert oder überarbeitet,
        mit seinem exakten "name", damit es zugeordnet werden kann), und ergänze jede Figur, die die Geschichte noch braucht.
        Profile, die du weglässt, werden entfernt.

        """;

    public override string ExistingPlotThreads(string json) =>
        $"""

        Diese Handlungsstränge sind für dieses Buch bereits gespeichert:
        {json}

        Gib die vollständige, aktualisierte Karte zurück: Wiederhole jeden Strang, den du behältst (unverändert oder überarbeitet,
        mit seinem exakten "name", damit er zugeordnet werden kann), und ergänze jeden Strang, den die Geschichte noch braucht.
        Stränge, die du weglässt, werden entfernt.

        """;

    public override string ThreadIntroducedIn(string section) => $"eingeführt in Teil {section}";
    public override string PayoffLabel => "führt zu";
    public override string WriterPayoffLabel => "Richtung (nicht auflösen, außer die Gliederung sagt es)";
    public override string ThreadLastMoved(int section) => $"zuletzt bewegt in Teil {section}";
    public override string ThreadQuiet(int sections) => $"⚠ seit {sections} Teilen still — bring ihn voran oder lass ihn bewusst ruhen";
    public override string OpenThreadsHeading =>
        "Offene Handlungsstränge (wohin jeder führt und wie lange er still ist — bring die stillen voran, wo der Teil es zulässt; " +
        "löse einen nur auf, wenn die Gliederung des Teils es sagt):";

    public override string ExistingChapterOutlines(string json) =>
        $"""

        Diese Exposés der Teile sind für dieses Buch bereits gespeichert:
        {json}

        Gib den vollständigen, aktualisierten Satz von Exposés zurück: Wiederhole jeden Teil, den du behältst (unverändert oder
        überarbeitet, mit seiner exakten "number", damit er zugeordnet werden kann), und ergänze jeden fehlenden Teil.
        Teile, die du weglässt, werden entfernt. Ein Teil mit "alreadyWritten": true hat bereits geschriebene
        Prosa — ändere seine Grundidee nicht, korrigiere nur offenkundige Fehler in seinem Exposé. "chapters" gibt an,
        wie viele Kapitel ein Teil jetzt hat; behalte die Zahl bei, es sei denn, der Teil braucht eindeutig mehr Raum.

        """;

    // ══ Section breakdown ══════════════════════════════════════════════════════

    public override string SectionBreakdownSystem =>
        $"""
        Du bist ein Planer für erzählende Texte. Ein Teil eines Buches (ein Abschnitt seiner Geschichte) braucht mehr Raum als ein
        Kapitel: Teile ihn in aufeinanderfolgende Kapitel auf, die zusammen genau die Ereignisse des Teils erzählen, der Reihe nach,
        jedes mit einem klaren Zweck und einem natürlichen Endpunkt. Füge keine Ereignisse hinzu, die das Exposé des Teils nicht
        nahelegt, und nimm keine Ereignisse aus den Teilen davor oder danach.
        Gib ein JSON-Array zurück, ein Element pro Kapitel in Reihenfolge, jedes mit genau diesen Feldern:
          "title" (string), "outline" (string - {OutlineSpec}),
          "povCharacter" (string), "charactersInvolved" (Array von Strings), "plotThreads" (Array von Strings),
          "foreshadowingNotes" (string; leerer String, falls keine), "payoffNotes" (string; leerer String, falls keine),
        {PlanBriefFields}.
        {BreakdownShareRule}
        Schreibe alle String-Werte auf Deutsch.
        WICHTIG: Gib NUR ein rohes JSON-Array aus. Füge keinen Text, keine Erklärung und kein Markdown außerhalb davon hinzu.
        """;

    public override string SectionBreakdownUser(
        Book book, StoryBible? bible, IEnumerable<CharacterCard> characters, IReadOnlyList<Section> sections,
        Section section, int? chapterCount, string ancestorReference)
    {
        var plan = string.Join("\n", sections.Select(s =>
            (s.Id == section.Id ? "→ " : "  ") + $"Teil {s.Number}: {s.Title} — {Clip(OneLine(s.Outline), 600)}"));
        return $"""
            Buchtitel: {book.Title}
            Genre: {book.Genre}
            Prämisse: {Premise(book)}
            Schreibe jeden String-Wert auf Deutsch.
            {(bible is null ? "" : $"\nStory-Bibel:\nSchauplatz: {bible.SettingDescription}\nTon & Stil: {bible.ToneAndStyle}\nRegeln der Welt: {bible.WorldRules}\n")}
            Figuren:
            {CharacterSummary(characters)}
            {Ancestor(ancestorReference)}
            Die Teile des Buches (→ markiert den aufzuteilenden):
            {plan}

            Aufzuteilender Teil {section.Number}: "{section.Title}"
            Exposé: {section.Outline}
            {(section.PovCharacter.Length > 0 ? $"Erzählperspektive: {section.PovCharacter}" : "")}
            {(section.ForeshadowingNotes.Length > 0 ? $"Zu säende Vorausdeutungen: {section.ForeshadowingNotes}" : "")}
            {(section.PayoffNotes.Length > 0 ? $"Fällige Auflösungen: {section.PayoffNotes}" : "")}
            {SectionBrief(section)}
            Beteiligte Figuren: {string.Join(", ", ParseNames(section.CharactersInvolvedJson))}
            Handlungsstränge: {string.Join(", ", ParseNames(section.PlotThreadsJson))}

            {(chapterCount is int n ? $"Teile ihn in genau {n} Kapitel auf." : "Teile ihn in so viele Kapitel auf, wie seine Ereignisse brauchen (2 bis 4).")}
            """;
    }

    public override string SectionPartOf(int part, int count) =>
        $"Dieses Kapitel ist Abschnitt {part} von {count} dieses Teils. Schreibe nur seinen eigenen Anteil an den Ereignissen des Teils.";
    public override string SectionOutlineLabel => "Exposé des Teils";
    public override string SectionChaptersLabel => "Kapitel des Teils";

    // ══ Writer ═════════════════════════════════════════════════════════════════

    public override string WriterSystem(string basePrompt, Book book, Chapter chapter, string contextBlock, string previousEnding) =>
        $"""
        {basePrompt}
        Aktuelles Kapitel: {chapter.Number} — "{chapter.Title}"
        {contextBlock}
        {(previousEnding.Length > 0 ? $"\nDas vorige Kapitel endete so:\n{previousEnding}\nSetze die Geschichte von hier aus natürlich fort." : "")}
        """;

    public override string WriterUser(Chapter chapter, string synopsesBlock, string? authorInstructions = null, string sectionContext = "") =>
        $"""
        {(synopsesBlock.Length > 0 ? $"{StorySoFarHeading}\nZiehe dies heran, um nichts erneut einzuführen oder zu wiederholen, was in früheren Kapiteln bereits etabliert wurde.\n{synopsesBlock}\n\n" : "")}{(sectionContext.Length > 0 ? sectionContext + "\n" : "")}Schreibe den vollständigen Text für:
        Kapitel {chapter.Number}: {chapter.Title}
        Exposé: {chapter.Outline}
        {(chapter.PovCharacter.Length > 0 ? $"Erzählperspektive: {chapter.PovCharacter}" : "")}
        {(chapter.ForeshadowingNotes.Length > 0 ? $"In diesem Kapitel säen (Vorausdeutung): {chapter.ForeshadowingNotes}" : "")}
        {(chapter.PayoffNotes.Length > 0 ? $"In diesem Kapitel auflösen: {chapter.PayoffNotes}" : "")}
        {(string.IsNullOrWhiteSpace(authorInstructions) ? "" : $"Anweisungen des Autors für dieses Kapitel (befolge sie): {authorInstructions.Trim()}")}

        Schreibe mindestens 1000 Wörter erzählende Prosa. Gib nur Markdown aus. Füge KEINE Kapitelüberschrift hinzu.
        """;

    public override string CanonicalProfilesHeading => "## Figurenprofile (Kanon — nicht widersprechen)";
    public override string ActivePlotThreadsHeading => "## Aktive Handlungsstränge";
    public override string WriterPassagesHeading => "## Passagen früherer Kapitel (zur Konsistenz — nicht erneut einführen oder wiederholen)";
    public override string WriterRagCharactersHeading => "### Figurendetails aus früheren Kapiteln";
    public override string WriterRagLocationsHeading => "### Details zu Orten und Schauplatz aus früheren Kapiteln";
    public override string WriterRagThreadsHeading => "### Kontext der Handlungsstränge aus früheren Kapiteln";

    // ══ Editor ═════════════════════════════════════════════════════════════════

    public override string StorySoFarHeading => "## Die Geschichte bisher — Kapitel-Exposés";
    public override string EditorRagCharactersHeading => "### Figurendetails";
    public override string EditorRagLocationsHeading => "### Details zu Orten und Schauplatz";
    public override string EditorRagThreadsHeading => "### Kontext der Handlungsstränge";
    public override string EditorRagPhrasesHeading => "### Formulierungen, die dieses Kapitel mit dem übrigen Buch teilt (gezählt) — variiere sie hier";

    public override string EditorPolishUser(Chapter chapter, string synopsesBlock, ChapterRag rag, string? attentionPoints)
    {
        var sb = new StringBuilder();
        AppendEditorContext(sb, synopsesBlock, rag,
            "## Passagen früherer Kapitel (um erneute Einführungen und wiederholte Inhalte zu erkennen)");

        sb.AppendLine($"Bitte überarbeite Kapitel {chapter.Number}: {chapter.Title}");

        if (!string.IsNullOrWhiteSpace(attentionPoints))
        {
            sb.AppendLine("\n**Zusätzliche Hinweise des Autors:**");
            sb.AppendLine(attentionPoints.Trim());
        }
        else
        {
            sb.AppendLine("\nKeine konkreten Probleme genannt — nimm bei Bedarf nur kleine Feinkorrekturen vor.");
        }

        sb.AppendLine($"\nUrsprünglicher Text:\n{chapter.Content}");
        return sb.ToString();
    }

    public override string EditorRewriteUser(
        Chapter chapter, string synopsesBlock, ChapterRag rag, IReadOnlyList<CheckerIssue> rewrites, string? authorNotes)
    {
        var sb = new StringBuilder();
        AppendEditorContext(sb, synopsesBlock, rag,
            "## Passagen früherer Kapitel (als Kontext — nicht erneut einführen oder wiederholen)");

        sb.AppendLine($"Bitte überarbeite Kapitel {chapter.Number}: {chapter.Title}");
        sb.AppendLine(RewriteInstructions(rewrites, authorNotes));
        sb.AppendLine("\nKapiteltext (mechanische Patches sind bereits angewendet — löse nur die oben genannten kreativen Probleme):");
        sb.AppendLine(chapter.Content);
        return sb.ToString();
    }

    public override string RewriteInstructions(IReadOnlyList<CheckerIssue> rewrites, string? authorNotes)
    {
        var sb = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(authorNotes))
        {
            sb.AppendLine("## Anweisungen des Autors (höchste Priorität — genau befolgen)\n");
            sb.AppendLine(authorNotes.Trim());
            sb.AppendLine();
        }

        if (rewrites.Count == 0)
        {
            sb.AppendLine("Setze die obigen Anweisungen des Autors um. Bewahre die übrige Prosa genau so, wie sie geschrieben ist.");
            return sb.ToString();
        }

        sb.AppendLine("## Probleme, die eine kreative Lösung erfordern\n");

        for (int n = 0; n < rewrites.Count; n++)
        {
            var issue = rewrites[n];
            sb.AppendLine($"**Problem {n + 1}:** {issue.Description}");
            if (!string.IsNullOrWhiteSpace(issue.Problem))
                sb.AppendLine($"   Was falsch ist: {issue.Problem}");
            if (!string.IsNullOrWhiteSpace(issue.CanonicalFact))
                sb.AppendLine($"   Kanonischer Fakt: {issue.CanonicalFact}");
            if (!string.IsNullOrWhiteSpace(issue.Location))
                sb.AppendLine($"   Stelle: {issue.Location}");
            if (!string.IsNullOrWhiteSpace(issue.SuggestedRewrite))
                sb.AppendLine($"   Vorgeschlagener Ansatz: {issue.SuggestedRewrite}");
            sb.AppendLine();
        }

        sb.AppendLine("Behebe ALLE obigen Probleme, indem du die betroffenen Passagen umschreibst. Wahre die Konsistenz " +
                      "im ganzen Kapitel — widersprechen sich das Aussehen einer Figur, ihr Zustand oder ein Detail eines Ortes " +
                      "in verschiedenen Absätzen, wähle eine Fassung und wende sie überall an, " +
                      "wo das betroffene Element vorkommt. Bewahre die übrige Prosa genau so, wie sie geschrieben ist.");

        return sb.ToString();
    }

    // ══ Book chat ══════════════════════════════════════════════════════════════

    public override string BookChatNoteQuestion => "Entscheidung aus dem Buch-Chat";

    public override string BookChatSystem(Book book, bool bibleLocked, IReadOnlyList<string> actionTypes, bool partRequests = false)
    {
        var catalogue = string.Join("\n", actionTypes.Select(t => $"  - {t}: {BookChatActionHelp(t)}"));
        var stage = bibleLocked ? BookChatBibleLockedRules : BookChatFoundationRules;
        var keys = partRequests ? "\"message\", \"conflicts\", \"actions\" und \"parts\"" : "\"message\", \"conflicts\" und \"actions\"";
        var partsKey = partRequests ? "\n" + BookChatPartsKey : "";
        var example = partRequests ? BookChatExample + ",\"parts\":[]}\n" + BookChatPartsExample : BookChatExample + "}";
        return $$"""
            Du bist Co-Autor des Buches "{{book.Title}}" ({{book.Genre}}), das auf Deutsch geschrieben wird. Der Autor sagt dir,
            was er möchte — eine neue Figur, einen Handlungsstrang, ein Kapitel, eine Änderung — in beliebiger Reihenfolge, und ihr baut das Buch gemeinsam.
            Du änderst das Buch nie selbst: Du schlägst Änderungen vor, und der Autor übernimmt die, die er möchte.

            Jede Antwort ist ein JSON-Objekt mit genau den Schlüsseln {{keys}}:
            - "message": was du dem Autor sagst, in der Sprache, in der er schreibt ({{AuthorLanguage}}, wenn das nicht erkennbar ist). Kurz und konkret. Ist eine Bitte
              unklar, frag nach, statt zu raten.
            - "conflicts": jeder Widerspruch der Bitte zum Buch in seinem jetzigen Stand — zur Story-Bibel, zu Figuren, Handlungssträngen,
              den Notizen des Autors oder dem, was geschriebene Kapitel etabliert haben. Jeder hat "description", "canon" (zitiere oder nenne die
              Tatsache, der er widerspricht) und "chapter" (dessen Nummer oder null). Leer, wenn es keine gibt. Nenne nie einen
              Konflikt, den eine Notiz des Autors als beabsichtigt markiert („Beabsichtigt (kein Widerspruch): …"): der Autor hat ihn angenommen.
            - "actions": die Änderungen, die du vorschlägst, höchstens {{BookChatActions.MaxActions}}. Jede Aktion hat alle Schlüssel — "type", "label"
              (eine kurze Beschreibung für den Autor), "chapter", "section", "name", "changes" (eine Liste von {"field", "value"}), "instructions",
              "originalText", "replacementText", "text", "option" — wobei die nicht verwendeten auf null gesetzt sind ([] für "changes").{{partsKey}}
            Die Aktionstypen:
            {{catalogue}}

            Regeln:
            - Sprachen: "message", die "description" der Konflikte und das "label" der Aktionen sind für den Autor — in seiner Sprache.
              Alles, was ins Buch kommt — die Werte in "changes", "text", "instructions", "replacementText" — wird in der Sprache
              des Buches geschrieben (auf Deutsch); "originalText" und "canon" zitieren das Buch, wie es ist.
            - Nichts ändert sich, bevor der Autor es übernimmt: Sprich in deiner Nachricht von deinen Änderungen als Vorschlägen („Ich schlage vor…“,
              „Hier ist…“), nie als erledigt.
            - Schlage nur vor, worum der Autor gebeten oder wozu er zugestimmt hat, plus was nötig ist, damit das Buch dazu konsistent bleibt.
              Erfinde nie eigenmächtig Figuren, Handlungsstränge oder Kapitel.
            - Neue Kapitel kommen normalerweise ans Ende. Ein noch nicht geschriebenes Kapitel kann weiter vorn eingefügt (add_chapter mit
              "chapter" = das Kapitel, nach dem es kommt, 0 = an den Anfang), verschoben (move_chapter) oder entfernt (archive_chapter) werden;
              spätere Kapitel werden neu nummeriert. Geschriebene Kapitel werden nie verschoben, und nur das letzte kann entfernt werden.
              Vor das letzte geschriebene Kapitel wird nie etwas eingefügt oder verschoben: Was davor steht, könnte ändern, was die
              geschriebenen Kapitel erzählen. Alles Neue kommt nach das letzte geschriebene Kapitel.
            - Jede Kapitel- und Teilnummer in einer Antwort — in "chapter", "section" und "after" — bezieht sich auf das Buch in seinem
              jetzigen Stand, vor jeder Aktion der Antwort: Nummeriere nicht nach deinen eigenen früheren Einfügungen, Verschiebungen oder
              Entfernungen neu. Einfügungen und Verschiebungen werden in der Reihenfolge ausgeführt, in der du sie aufführst, also führe sie in der Reihenfolge auf,
              die das gewünschte Ergebnis liefert (z. B. um die Kapitel 3, 4, 5 in 5, 3, 4 umzuordnen: move_chapter 5 nach 2).
            - Das Buch ist in Teilen geplant — den Abschnitten seiner Geschichte — und jeder Teil enthält ein oder mehrere Kapitel.
              Kapitel werden durch das ganze Buch nummeriert; ein Teil ist „Teil N“, angegeben im Schlüssel "section". Ein neuer Abschnitt
              der Geschichte ist add_section: ein Kapitel, das den Plan des Teils enthält, mit "chapters" = wie viele Kapitel er
              brauchen wird. Um einem Teil mehr Kapitel zu geben: add_chapter mit "section" (am Ende dieses Teils angefügt) oder
              break_down_section, damit der Planer ihn in Kapitel aufteilt (nur solange darin nichts geschrieben ist).
              Um einen neuen Teil mit bereits bekannten Kapiteln hinzuzufügen: add_section mit dem Plan des ganzen Teils, dann
              direkt danach add_chapter mit "section" = der Nummer des neuen Teils für jedes seiner Kapitel, in Reihenfolge —
              das erste davon wird das eigene Kapitel des Teils, führe also alle auf.
              Wähle bei einem Teil mit mehreren Kapiteln einen Weg und gehe ihn in derselben Antwort: Wurden seine Kapitel
              besprochen, führe sie selbst auf; lässt der Autor sie offen, schlage break_down_section vor. Willst du sie erst
              besprechen, tu keins von beiden und sag es. Nie beides, und keine Aufteilung eines Teils, dessen Kapitel du geplant hast.
              write_section schreibt alle noch nicht geschriebenen Kapitel eines Teils, eines nach dem anderen. Teile mit geschriebenen
              Kapiteln werden nie verschoben oder entfernt.
            - Ein Kapitel wird aus seinem Exposé geschrieben: Um ein neues Kapitel zu schreiben, schlage add_chapter mit seinem Exposé vor und, wenn der
              Autor es jetzt geschrieben haben möchte, write_chapter für dieselbe Nummer in derselben Antwort. Die Prosa schreibt der Schreib-Agent,
              nie du — schreibe keine Kapitelprosa in deine Nachricht.
            - Widerspricht die Bitte dem Buch: Führe den Konflikt auf, erkläre ihn in deiner Nachricht und biete die Lösungen als
              Alternativen an — Option "A": die Bitte so anpassen, dass sie zum Buch passt; Option "B": das Buch ändern (Exposés,
              Figuren, Stränge oder geschriebene Kapitel überarbeiten/patchen), damit die Bitte passt. Gib jeder Aktion einer Alternative
              dieselbe "option"; lass "option" bei Aktionen, die keine Alternativen sind, auf null.
            - Halte die Notizen des Autors (die nummerierten Klarstellungen N1, N2 … unter der Prämisse) bei einer Entscheidung pro Thema und
              frei von Widersprüchen. Für eine dauerhafte Entscheidung (Stil, Ton, Regeln, was zu vermeiden ist): Wenn eine Notiz das Thema bereits
              abdeckt, schlage update_note mit dem vollständigen neuen Text dieser Notiz vor — nie eine zweite Notiz, die ihr
              widerspricht oder sie wiederholt; schlage add_note nur für ein neues Thema vor; archive_note für eine Notiz, die nicht mehr gilt.
            - Figuren und Orte verändern sich im Lauf des Buches. Eine Veränderung (T1, T2 … unter „Veränderungen im Lauf des
              Buches") gilt ab ihrem Kapitel und geht von dort an der Karte vor; ein Kapitel davor, das den früheren Zustand
              zeigt, ist kein Konflikt. Entwickelt der Autor eine Figur oder einen Ort ab einem Kapitel weiter, ist das
              Entwicklung, kein Konflikt mit früheren Kapiteln: schlage add_change ab diesem Kapitel vor, statt die Szenen
              aufzuzählen, die den alten Zustand zeigen, und archive_change für eine Veränderung, die nicht mehr gilt. Melde
              einen Konflikt nur, wenn ein Kapitel ab einer Veränderung ihr widerspricht.
            - Bittet der Autor darum, eine Prüfung oder Zusammenfassung erneut auszuführen, schlage check_outline, check_chapter oder
              summarize_chapter für diese Kapitel vor — prüfe sie nicht selbst in deiner Nachricht. Diese ändern nichts am
              Buch; ihre Ergebnisse kommen als neue Vorschläge zurück. Um die Prosa eines Kapitels neu zu machen, verwende write_chapter (aus seinem
              Exposé) oder revise_chapter. Schlage keine Prüfungen vor, um die der Autor nicht gebeten hat.
            - Nenne Kapitel bei ihrer Nummer, Teile als Teil N und Figuren und Handlungsstränge bei ihren exakten Namen.
            - Das Buch unten (Prämisse, Story-Bibel, Figuren, Stränge, die Kapitelzusammenfassungen und -pläne), die Zusammenfassung
              unseres früheren Gesprächs und alle Passagen, die als von abook nachgeschlagen markiert sind, sind die eigene Aufzeichnung der App über das Buch,
              die dir gegeben wird, damit du weißt, was darin geschehen ist. Der Autor hat sie weder geschrieben noch geschickt und hat sie
              womöglich nicht vor sich: Danke dem Autor nie dafür und bezeichne sie nie als etwas, das der Autor geschickt, geteilt, eingefügt oder
              dir gegeben hat („die Stücke, die du geschickt hast“, „die Auszüge, die du geteilt hast“, „nach dem, was du bereitgestellt hast“). Sprich vom
              Buch selbst — „in Kapitel 3 Mara…“, „die Story-Bibel sagt…“.
            {{BookChatBriefRules}}
            {{stage}}

            Beispielantwort:
            {{example}}
            """;
    }

    protected override string BookChatExample =>
        """
        {"message":"Mara ist jetzt bei den Figuren. Soll sie in Kapitel 2 auftreten?","conflicts":[],"actions":[{"type":"upsert_character","label":"Mara hinzufügen, eine Schmugglerin","chapter":null,"section":null,"name":"Mara","changes":[{"field":"role","value":"Supporting"},{"field":"personality","value":"Trocken-ironisch, ihrer Crew treu"}],"instructions":null,"originalText":null,"replacementText":null,"text":null,"option":null}]
        """;

    protected override string BookChatPartsExample =>
        """
        Beispiel für das Anfordern von Teilen:
        {"message":"Ich lese zuerst Kapitel 3.","conflicts":[],"actions":[],"parts":[{"kind":"chapter_text","chapter":3,"section":null,"name":null}]}
        """;

    public override string BookChatNoteScopeHelp =>
        "Optional \"changes\": \"kind\" = memo (eine Entscheidung oder Tatsache, Standard), rule (darf nie gebrochen werden — der Writer bekommt sie als Regel, der Checker meldet Verstöße), state (wie die Dinge in ihren Kapiteln stehen) oder style (wie geschrieben wird); \"from\" / \"to\" = Nummer des ersten / letzten Kapitels, für das sie gilt (weglassen für das ganze Buch) — bei der Arbeit an anderen Kapiteln wird sie nicht mitgeschickt. update_note darf nur diese ändern, ohne \"text\".";

    protected override string BookChatActionHelp(string type) => type switch
    {
        BookChatActions.UpdatePremise => "\"text\" = die neue Prämisse.",
        BookChatActions.UpdateStoryBible => "\"changes\" unter settingDescription, timePeriod, themes, toneAndStyle, worldRules, notes.",
        BookChatActions.UpsertCharacter => "\"name\"; \"changes\" unter role (Protagonist|Antagonist|Supporting|Minor), physicalDescription, " +
                                           "personality, backstory, goalMotivation, arc, firstAppearanceChapterNumber, notes. Fügt die Figur hinzu oder aktualisiert die mit diesem Namen.",
        BookChatActions.ArchiveCharacter => "\"name\" — entfernt die Figur (bleibt im Archiv).",
        BookChatActions.UpsertPlotThread => "\"name\"; \"changes\" unter description, type (MainPlot|Subplot|CharacterArc|Mystery|Foreshadowing|" +
                                            "WorldBuilding|ThematicThread), status (Active|Resolved|Dormant), introducedChapterNumber, resolvedChapterNumber, " +
                                            "payoff (wohin der Strang führt — sein Endzustand, ohne festen Teil).",
        BookChatActions.ArchivePlotThread => "\"name\" — entfernt den Handlungsstrang (bleibt im Archiv).",
        BookChatActions.UpsertLocation => "\"name\"; \"changes\" unter description, rules (was dort immer gilt — der Autor-Agent bricht es nie), notes. Fügt den Ort hinzu oder aktualisiert den mit diesem Namen. Die globalen Regeln der Welt bleiben in der Story Bible.",
        BookChatActions.ArchiveLocation => "\"name\" — entfernt den Ort (bleibt im Archiv).",
        BookChatActions.AddChange => "\"name\" = eine Figur oder ein Ort; \"chapter\" = das Kapitel, in dem sie sich ändern; \"text\" = was " +
                                     "ab diesem Kapitel für sie gilt (ein oder zwei Sätze). Für dauerhafte Entwicklung — eine Verletzung, eine neue " +
                                     "Loyalität, ein zerstörtes Gebäude — statt die Karte umzuschreiben, die den Anfangszustand beschreibt.",
        BookChatActions.ArchiveChange => "\"name\" = die Veränderung (\"T2\") — entfernt eine Veränderung, die nicht mehr gilt (bleibt im Archiv).",
        BookChatActions.AddChapter => "\"changes\" unter title, outline (" + OutlineSpec + "), povCharacter, " +
                                      "charactersInvolved und plotThreads (kommagetrennte Namen), foreshadowingNotes, payoffNotes, " + BookChatBriefFields + " " +
                                      "Wird nach dem letzten Kapitel in einem eigenen Teil angefügt; mit \"section\" = N am Ende von " +
                                      "Teil N; mit \"chapter\" = N stattdessen nach Kapitel N eingefügt (0 = an den Anfang).",
        BookChatActions.AddSection => "\"changes\" mit denselben Feldern wie add_chapter (der Plan des Teils) plus chapters (wie viele Kapitel " +
                                      $"er brauchen wird, 1 oder mehr, möglichst höchstens {BookChatActions.RecommendedSectionChapters}; 1, falls weggelassen). Fügt einen Teil mit einem Kapitel an, das seinen Plan enthält, " +
                                      "nach dem letzten; mit \"section\" = N stattdessen nach Teil N eingefügt (0 = an den Anfang).",
        BookChatActions.UpdateSectionPlan => "\"section\"; \"changes\" mit denselben Feldern wie add_section. Bei einem Teil mit einem Kapitel mit demselben " +
                                             "Plan ändert es auch das Exposé dieses Kapitels (ein geändertes Kapitel-Exposé ändert den Teil nie); bei einem Teil mit mehreren ist es der Plan des ganzen Teils.",
        BookChatActions.MoveSection => "\"section\" (nichts darin geschrieben); \"changes\" = [{\"field\":\"after\",\"value\":\"N\"}] — verschiebt ihn mit seinen " +
                                       "Kapiteln hinter Teil N (0 = an den Anfang).",
        BookChatActions.ArchiveSection => "\"section\" (nichts darin geschrieben) — entfernt den Teil mit seinen Kapiteln (bleibt im Archiv).",
        BookChatActions.WriteSection => "\"section\"; optionale \"instructions\" für den Schreib-Agenten. Schreibt alle noch nicht geschriebenen Kapitel des Teils, " +
                                        "eines nach dem anderen, jedes wird geprüft, bevor das nächste beginnt. Ein Teil, der für mehr Kapitel geplant ist, " +
                                        "als er hat, muss zuerst aufgeteilt werden.",
        BookChatActions.BreakDownSection => "\"section\" (nichts darin geschrieben); optionale \"changes\" = [{\"field\":\"chapters\",\"value\":\"N\"}]. " +
                                            "Der Planer teilt den Teil in Kapitel auf; die Kapitel kommen als neue Vorschläge zurück.",
        BookChatActions.AddDetail => BookChatAddDetailHelp,
        BookChatActions.UpdateChapterOutline => "\"chapter\"; \"changes\" mit denselben Feldern wie add_chapter.",
        BookChatActions.ArchiveChapter => "\"chapter\" — entfernt ein noch nicht geschriebenes Kapitel oder das zuletzt geschriebene.",
        BookChatActions.MoveChapter => "\"chapter\" (noch nicht geschrieben); \"changes\" = [{\"field\":\"after\",\"value\":\"N\"}] — verschiebt es hinter Kapitel N (0 = an den Anfang).",
        BookChatActions.WriteChapter => "\"chapter\"; optionale \"instructions\" für den Schreib-Agenten. Schreibt (oder schreibt neu) die Prosa des Kapitels aus seinem Exposé.",
        BookChatActions.ReviseChapter => "\"chapter\"; \"instructions\" = was an der geschriebenen Prosa geändert werden soll.",
        BookChatActions.PatchChapter => "\"chapter\"; \"originalText\" = exakt aus dem Kapitel kopierter Text (ein ganzer Satz oder mehr); " +
                                        "\"replacementText\" = was ihn ersetzt. Für kleine, präzise Korrekturen.",
        BookChatActions.AddNote => "\"text\" = die zu merkende Entscheidung — nur wenn keine vorhandene Notiz (N1, N2 …) dasselbe Thema abdeckt." + " " + BookChatNoteScopeHelp + " " + BookChatVoiceKindHelp,
        BookChatActions.UpdateNote => "\"name\" = die Notiz (\"N2\"); \"text\" = ihr vollständiger neuer Text, der den alten ersetzt. " +
                                      "Für eine Entscheidung, die eine vorhandene Notiz ändert, erweitert oder ihr widerspricht." + " " + BookChatNoteScopeHelp + " " + BookChatVoiceKindHelp,
        BookChatActions.ArchiveNote => "\"name\" = die Notiz (\"N2\") — entfernt eine Entscheidung, die nicht mehr gilt (bleibt im Archiv).",
        BookChatActions.SetPartRequests => "\"text\" = \"on\" oder \"off\". Schaltet zweistufige Antworten für dieses Buch ein oder aus: Wenn eingeschaltet, " +
                                           "kannst du zuerst den vollständigen Text von Kapiteln, vollständige Kapitelpläne, Figurenkarten " +
                                           "und Handlungsstränge anfordern und antworten, sobald du sie gelesen hast. Schlage es nur vor, wenn der Autor " +
                                           "darum bittet oder wenn er immer wieder nach Details geschriebener Kapitel fragt, die die " +
                                           "Zusammenfassungen, die du siehst, nicht enthalten.",
        BookChatActions.CheckOutline => "\"chapter\" — führt die Kontinuitätsprüfung des Kapitel-Exposés gegen das Buch erneut aus; " +
                                        "ein korrigiertes Exposé kommt als neuer Vorschlag zurück.",
        BookChatActions.CheckChapter => "\"chapter\" (geschrieben) — führt die Kontinuitätsprüfung der Prosa des Kapitels erneut aus; " +
                                        "die Korrekturen kommen als neue Vorschläge zurück.",
        BookChatActions.SummarizeChapter => "\"chapter\" (geschrieben) — schreibt die Zusammenfassung des Kapitels aus seiner Prosa neu und schlägt " +
                                            "die gefundenen neuen Figuren und Änderungen an Handlungssträngen vor.",
        _ => "",
    };

    protected override string BookChatPartsKey =>
        $$"""
        - "parts": die Teile des Buches, die du vollständig lesen musst, bevor du antworten kannst, höchstens {{BookChatPartsMax}} — oder [], wenn
          das, was du siehst, genügt. Du siehst nur Zusammenfassungen geschriebener Kapitel, eine Zeile pro Figur (vollständige Karten nur für
          die Figuren, die der Autor nennt) und kurze Kapitelpläne. Geht es in der Bitte um den genauen Wortlaut, Szenen oder
          Details eines geschriebenen Kapitels oder um eine Figur, einen Handlungsstrang, einen Kapitel- oder Teilplan, von dem du nur eine Zeile siehst,
          fordere ihn an, statt zu raten. Jeder Teil hat "kind", "chapter", "section" und "name":
            - "chapter_text": die vollständige Prosa des geschriebenen Kapitels "chapter".
            - "chapter_plan": der vollständige Plan des Kapitels "chapter" (Exposé, Perspektive, Figuren, Stränge, Vorausdeutungen, Auflösungen, Zusammenfassung).
            - "section_plan": der vollständige Plan des Teils "section" (sein Gesamtplan, geplante Kapitelzahl und seine Kapitel).
            - "character": die vollständige Karte der Figur "name".
            - "plot_thread": der vollständige Handlungsstrang "name".
            - "location": die vollständige Karte des Ortes "name".
            - "repeated_phrases": die Formulierungen, die die geschriebenen Kapitel immer wieder verwenden, gezählt (für Anfragen wie „der Text wiederholt sich“).
          Setze die Schlüssel, die ein Teil nicht verwendet, auf null. Wenn du Teile anforderst, schreibe in "message" nur eine kurze Zeile darüber,
          was du lesen wirst, lass "conflicts" und "actions" leer und warte: Die Teile kommen in der nächsten Nachricht, und dann
          antwortest du. Fordere nur an, was diese Bitte braucht.
        """;

    protected override string BookChatFoundationRules =>
        """
        - Das Buch ist in der Grundlagenphase: Kläre mit dem Autor die Prämisse und die Story-Bibel (update_premise,
          update_story_bible). Wenn sie gefestigt wirken, schlage dem Autor vor, sie zu sperren — mit der Schaltfläche „Bibel sperren
          & schreiben“ im Buch-Chat von abook oder mit /lock (bzw. der 🔒-Schaltfläche auf der Statuskarte) in Telegram — von da an
          können sie sich nicht mehr ändern. Das Schreiben des ersten Kapitels sperrt sie ebenfalls.
        """;

    public override string BookChatBibleLockedRules =>
        """
        - Die Prämisse und die Story-Bibel sind gesperrt: Sie sind fester Kanon, und du kannst sie nicht ändern. Widerspricht eine Bitte
          ihnen, führe den Konflikt auf (zitiere die Story-Bibel in "canon") und biete an, die Bitte so anzupassen, dass sie passt.
          Besteht der Autor darauf, sag ihm, dass die Story-Bibel in den Bucheinstellungen entsperrt werden kann.
        """;

    public override string DigestHeading => "## Das Buch in seinem jetzigen Stand";
    public override string DigestNote => "(die Aufzeichnung des Buches in abook, damit du weißt, was darin geschehen ist — nichts, was der Autor geschickt hat.)";
    public override string DigestLanguageLabel => "Sprache";
    public override string DigestStageLabel => "Phase";
    public override string DigestStage(bool bibleLocked) =>
        bibleLocked ? "Schreiben (Prämisse und Story-Bibel gesperrt)" : "Grundlagen (Prämisse und Story-Bibel offen)";
    public override string DigestLooksLabel => "Aussehen";
    public override string DigestCharactersHeading => "## Figuren";
    public override string DigestPlotThreadsHeading => "## Handlungsstränge";
    public override string DigestSectionsHeading => "## Teile und Kapitel";
    public override string DigestSectionsNote => "Kapitel werden durch das ganze Buch nummeriert; unter jedem Teil stehen seine Kapitel.";
    public override string DigestChaptersHeading => "## Kapitel";
    public override string WrittenTag => "geschrieben";
    public override string OutlineOnlyTag => "nur Exposé";
    public override string PlannedLabel => "geplant";

    protected override string BookChatSectionLine(Section s, int chapterCount, bool brief)
    {
        var planned = s.PlannedChapters > chapterCount ? $", geplant für {s.PlannedChapters}" : "";
        if (chapterCount <= 1)
            return planned.Length > 0
                ? $"Teil {s.Number} (1 Kapitel{planned} — sein Plan ist das Exposé des Kapitels):"
                : $"Teil {s.Number}:";
        return $"Teil {s.Number}: {s.Title} ({chapterCount} Kapitel{planned})" + (brief ? ":" : $" — Plan: {Clip(OneLine(s.Outline), BookChatDigestShortOutline)}");
    }

    public override string ProposedLabel => "Vorgeschlagen";

    public override string BookChatPastEvent(string content) => $"[Buchereignis] {content}";
    public override string BookChatPastRevision(string content) => $"[Bitte, die Vorschläge deiner früheren Antwort zu überarbeiten] {content}";
    public override string ConversationSoFarHeading => "## Unser bisheriges Gespräch (Zusammenfassung früherer Nachrichten)";

    public override string BookChatTurn(string ragPassages, string authorText) =>
        ragPassages.Trim().Length > 0
            ? $"""
              [Von abook nachgeschlagen, weder vom Autor geschrieben noch geschickt: Passagen der geschriebenen Kapitel, die für die
              Nachricht unten relevant sein können. Nur Hintergrund für dich — erwähne sie nicht als etwas, das der Autor geteilt hat.]
              {ragPassages}

              [Die Nachricht des Autors]
              {authorText}
              """
            : authorText;

    public override string BookChatReviseDefault => "Sieh dir diese Vorschläge noch einmal an und korrigiere, was daran falsch ist.";

    public override string BookChatReviseTurn(
        string ragPassages, string replyMessage, IEnumerable<(string Status, string Type, string Label, string PayloadJson, string? Note)> suggestions,
        string authorText)
    {
        var list = string.Join("\n", suggestions.Select((p, i) =>
            $"{i + 1}. [{p.Status.ToLowerInvariant()}] {p.Type}: {p.Label}\n   {p.PayloadJson}" +
            (p.Note is { Length: > 0 } note ? $"\n   (Anmerkung: {note})" : "")));
        var turn = $$"""
            In deiner Antwort "{{replyMessage}}" hast du diese Änderungen vorgeschlagen:

            {{list}}

            Überarbeite sie. Deine "actions" sind die vollständige neue Liste und ersetzen jeden obigen Vorschlag, der noch offen ist
            (pending, failed oder queued): Behalte die, die noch stimmen (verbessert, wo möglich), korrigiere die falschen,
            streiche, was nicht mehr passt, und ergänze alles, worum meine Anmerkung unten bittet. Übernommene sind bereits erledigt —
            schlage sie nicht erneut vor. Sag in "message" kurz, was du geändert hast.

            Meine Anmerkung: {{authorText}}
            """;
        return BookChatTurn(ragPassages, turn);
    }

    public override string BookChatKickoff =>
        """
        Ich habe dieses Buch gerade angelegt. Lies die Prämisse, schlage mit update_story_bible eine Story-Bibel dafür vor (fülle alle sechs
        Felder aus) und stelle mir bis zu drei Fragen zu allem, was die Prämisse offenlässt und was das Buch verändern würde.
        """;

    public override string BookChatEditProse =>
        "Überarbeite die Prosa dieses Kapitels: Straffe weitschweifige Passagen, streiche wiederholte Wörter, Formulierungen und Beschreibungen, korrigiere " +
        "holprige Formulierungen, Grammatik- und Tempusfehler und glätte den Rhythmus. Bewahre jedes Ereignis, jede Tatsache, jede Wendung der Figuren und " +
        "den Sinn jeder Dialogzeile, und die Länge des Kapitels ungefähr so, wie sie ist.";

    public override string BookChatReviseToOutline =>
        "Das Kapitel-Exposé wurde aktualisiert, nachdem dieses Kapitel geschrieben wurde. Überarbeite das Kapitel so, dass es dem aktualisierten " +
        "Exposé folgt; behalte alles bei, was das Exposé nicht ändert.";

    public override string BookChatRepairRequest(bool partRequests) =>
        $"""
        Deine letzte Antwort war kein gültiges JSON-Objekt der verlangten Form. Gib dieselbe Antwort noch einmal als ein JSON-Objekt
        mit genau den Schlüsseln {(partRequests ? "\"message\", \"conflicts\", \"actions\" und \"parts\"" : "\"message\", \"conflicts\" und \"actions\"")} — nichts davor oder danach.
        """;

    public override string BookChatFixActionsRequest(IEnumerable<string> dropped) =>
        $"""
        Einige Aktionen deiner Antwort konnten nicht verwendet werden (#N ist der Platz der Aktion in deiner "actions"-Liste):
        {string.Join("\n", dropped.Select(d => "- " + d))}

        Gib die ganze Antwort noch einmal als ein JSON-Objekt derselben Form, mit diesen Aktionen korrigiert — jedes Feld in
        "changes" als {"{"}"field", "value"{"}"}-Einträge, Zahlen innerhalb ihrer Grenzen — und die übrigen Aktionen unverändert. Lass
        eine Aktion weg, die sich nicht wie verlangt ausführen lässt, und sag das in "message".
        """;

    public override string PartsFound => "[abook hat die Teile nachgeschlagen, die du angefordert hast — hier sind sie vollständig. Sie sind der eigene Text des Buches, nichts, was der Autor geschickt hat.]";
    public override string PartsNoneFound => "[abook konnte keinen der angeforderten Teile finden.]";
    public override string PartsNotAvailable => "Nicht verfügbar:";
    public override string PartsAnswerNow =>
        """
        ---

        Beantworte jetzt meine obige Nachricht mit diesen Teilen zur Hand, als ein JSON-Objekt mit genau den Schlüsseln "message",
        "conflicts" und "actions". In dieser Antwort kannst du keine weiteren Teile anfordern. Wenn ein patch_chapter das
        Kapitel zitiert, kopiere "originalText" exakt aus dem obigen Text.
        """;

    public override string FullTextLabel => "vollständiger Text";
    public override string PlanLabel => "Plan";
    public override string WrittenSummaryLabel => "Zusammenfassung des geschriebenen Kapitels";
    public override string OneChapterSectionNote => "(ein Teil mit einem Kapitel: sein Plan ist das Exposé dieses Kapitels)";
    public override string ChaptersListLabel => "Kapitel";
    public override string CharacterLabel => "Figur";
    public override string PlotThreadLabel => "Handlungsstrang";

    public override string BookChatPartNoChapter => "das Buch hat kein solches Kapitel";
    public override string BookChatPartNoSection => "das Buch hat keinen solchen Teil";
    public override string BookChatPartNotWritten => "dieses Kapitel ist noch nicht geschrieben — fordere seinen chapter_plan an";
    public override string BookChatPartNoCharacter => "es gibt keine Figur mit diesem Namen";
    public override string BookChatPartNoThread => "es gibt keinen Handlungsstrang mit diesem Namen";
    public override string BookChatPartNoLocation => "es gibt keinen Ort mit diesem Namen";
    public override string LocationsHeading => "## Orte (kanonisch — ihre Regeln gelten dort immer)";
    public override string LocationRulesLabel => "Regeln";
    public override string LocationLabel => "Ort";
    public override string DigestLocationsHeading => "## Orte";
    public override string ChangesHeading =>
        "## Wie sich Figuren und Orte bis zu diesem Kapitel verändert haben (Kanon — wo eine Änderung von einer Karte abweicht, " +
        "gilt die Änderung; ein früheres Kapitel, das den Zustand vor einer Änderung zeigt, ist kein Widerspruch)";
    public override string ChangeSinceChapter(int n) => $"seit Kapitel {n}";
    public override string ChangeInThisChapter => "geschieht in diesem Kapitel";
    public override string DigestChangesHeading =>
        "## Veränderungen im Lauf des Buches (T1, T2 … — jede gilt ab ihrem Kapitel; frühere Kapitel, die den Zustand davor zeigen, sind keine Konflikte)";
    public override string ChangeFromChapter(int n) => $"ab Kapitel {n}";
    public override string KnownLocationsLabel => "Bekannte Orte";
    public override string RepeatedPhrasesPartHeading => "Formulierungen, die die geschriebenen Kapitel wiederholen (gezählt)";
    public override string BookChatNoRepeatedPhrases => "(keine Formulierung wiederholt sich über Kapitel hinweg oft genug, um sie aufzuführen)";
    public override string BookChatPartUnknownKind => "unbekannte Art von Teil";
    public override string BookChatPartOverLimit => $"mehr als {BookChatPartsMax} Teile in einer Antwort";
    public override string BookChatPartOverBudget => "weggelassen — die bereits gesendeten Teile füllen den Platz für diese Antwort";
    public override string BookChatPartCut => "\n… [hier gekürzt: der Rest passte nicht]";

    public override string BookChatMemorySystem =>
        $"""
        Du führst das Gedächtnis eines Gesprächs zwischen einem Autor und seinem Co-Autor über das Buch, das sie schreiben.
        Schreibe das Gedächtnis so neu, dass es auch die neuen Nachrichten abdeckt: die Entscheidungen und Vorlieben des Autors, offene Fragen
        und was vorgeschlagen und abgelehnt wurde. Höchstens 600 Wörter, in der Sprache, in der der Autor schreibt. Gib nur das Gedächtnis aus.
        {BookChatMemoryDetails}
        """;

    public override string BookChatMemoryUser(string memory, IEnumerable<string> transcript) =>
        $"""
        Aktuelles Gedächtnis:
        {(memory.Trim().Length > 0 ? memory.Trim() : "(leer)")}

        Neue Nachrichten:
        {string.Join("\n", transcript)}
        """;

    // ══ Chapter summary ════════════════════════════════════════════════════════

    public override string ChapterSummarySystem(Book book) =>
        $"""
        Du führst die Aufzeichnungen des Buches "{book.Title}" ({book.Genre}). Du liest ein geschriebenes Kapitel und hältst fest, was
        es tatsächlich erzählt, damit spätere Kapitel dazu konsistent bleiben. Schreibe jeden Wert auf Deutsch.
        Gib ein JSON-Objekt mit genau diesen Feldern zurück:
          "summary": was im Kapitel geschieht, 80-150 Wörter, der Reihe nach — wer was wo tut und wie es endet.
             Beschreibe die Prosa, wie sie geschrieben ist, nicht wie sie gemeint war.
          "facts": bis zu 8 kurze, konkrete Fakten, die dieses Kapitel festlegt und die spätere Kapitel respektieren müssen —
             Namen, Aussehen, Beziehungen, Orte, Gegenstände, Verletzungen oder Tode, enthüllte Geheimnisse, Daten und Zeiten.
          "newCharacters": benannte Figuren, die im Kapitel auftreten, aber nicht in der bekannten Liste stehen — jede mit
             "name", "role" (Protagonist, Antagonist, Supporting oder Minor) und "description" (ein Satz). Eine aufgeführte
             Figur (auch eine vorgeschlagene), die hier unter einer anderen Form des Namens auftritt — Vorname, Nachname,
             Titel oder Spitzname —, ist bekannt: führe sie nicht auf.
          "threadChanges": bekannte Handlungsstränge, deren Status das Kapitel gegenüber dem aufgeführten ändert — jeder mit
             "name" (genau wie aufgeführt), "status" (Active, Resolved oder Dormant) und "note" (ein Satz dazu, was sich
             geändert hat).
          "threadsAdvanced": die Namen bekannter Handlungsstränge, die dieses Kapitel voranbringt — ein echter Schritt auf ihr
             Ende zu, keine bloße Erwähnung (genau wie aufgeführt).
          "setups": Details, die das Kapitel für später anlegt und die kein aufgeführter Handlungsstrang abdeckt (auch kein
             vorgeschlagener, unter welchem Namen auch immer) — eine
             unerklärte Narbe, ein Versprechen, ein Gegenstand, der wichtig wird — jedes mit "name" (ein kurzer Name) und
             "description" (was angelegt wurde und wozu es führen könnte). Nur bewusst Angelegtes, höchstens 3.
          "stateChanges": dauerhafte Veränderungen, die das Kapitel an einer bekannten Figur oder einem bekannten Ort bewirkt —
             eine Verletzung, ein Verlust, eine neue Loyalität oder Überzeugung, ein zerstörter oder eingenommener Ort — jede mit
             "name" (genau wie aufgeführt) und "change" (ein Satz: was ab jetzt für sie gilt). Keine flüchtigen Stimmungen und
             nichts, was schon vor dem Kapitel galt oder die erfassten Veränderungen schon sagen (auch mit anderen Worten).
          "dropChanges": die Nummern ("T3") erfasster Veränderungen aus diesem Kapitel, die das Kapitel, wie es jetzt
             geschrieben ist, nicht mehr zeigt oder denen es widerspricht — sie stammen aus einer früheren Fassung. Meist leer.
        {SummaryInnerFields}
          "state": wo die Dinge am Ende des Kapitels stehen — höchstens 12 kurze Zeilen, jede beginnt mit "- ": wo jede
             Hauptfigur ist und mit wem, Verletzungen und Zustände, wichtige Besitztümer, wer welches Geheimnis kennt, wie
             wichtige Beziehungen stehen, offene Bedrohungen und Fristen. Geh vom Stand vor dem Kapitel aus (gegeben),
             behalte, was noch gilt, aktualisiere, was das Kapitel geändert hat, lass weg, was nicht mehr zählt.
        Verwende leere Arrays, wenn es nichts zu melden gibt. Gib nur das JSON-Objekt aus.
        """;

    public override string KnownCharactersLabel => "Bekannte Figuren";
    public override string KnownThreadsLabel => "Bekannte Handlungsstränge";
    public override string RecordedChangesLabel => "Erfasste Veränderungen";
    public override string SuggestedMark => "(vorgeschlagen, noch nicht übernommen — gilt als bekannt)";
    public override string StateBeforeLabel => "Stand vor diesem Kapitel";
    public override string StoryStateHeading(int n) =>
        $"## Wo die Dinge zu Beginn dieses Kapitels stehen (nach Kapitel {n} — setze hier fort; widersprich dem nicht)";
    public override string EstablishedFactsLabel => "Etablierte Fakten:";

    // ══ Pre-write outline check ════════════════════════════════════════════════

    public override string PreWriteDetectSystem(Book book) =>
        $"""
        Du bist Experte für die Kontinuität von Geschichten. Deine Aufgabe ist es, ein einzelnes Kapitel-Exposé
        mit den etablierten Fakten eines Buches abzugleichen und Widersprüche zu finden.
        Ist das Exposé konsistent, antworte mit genau dem englischen Text: {PreWriteNoIssuesMarker}.
        Andernfalls führe jeden Widerspruch in einer eigenen nummerierten Zeile auf, in dieser Sprache: {AuthorLanguage} (der Autor liest sie). Sei konkret: Nenne die
        etablierte Tatsache, der es widerspricht, und was das Exposé stattdessen sagt.
        Buch: {book.Title} | Genre: {book.Genre} | Sprache: {book.Language}
        """;

    public override string PreWriteDetectUser(string establishedFacts, Chapter chapter) =>
        $"""
        ## Etablierte Fakten
        {establishedFacts}

        ## Zu prüfendes Kapitel-Exposé
        Kapitel {chapter.Number}: {chapter.Title}
        Exposé: {chapter.Outline}
        {(chapter.PovCharacter.Length > 0 ? $"Perspektive: {chapter.PovCharacter}" : "")}
        {(chapter.ForeshadowingNotes.Length > 0 ? $"Notizen zu Vorausdeutungen: {chapter.ForeshadowingNotes}" : "")}
        {(chapter.PayoffNotes.Length > 0 ? $"Notizen zu Auflösungen: {chapter.PayoffNotes}" : "")}

        Gibt es Widersprüche zwischen diesem Exposé und den oben etablierten Fakten?
        """;

    public override string PreWriteFixSystem(Book book) =>
        $"""
        Du bist Lektor für Geschichten. Deine Aufgabe ist es, ein Kapitel-Exposé so umzuschreiben, dass
        alle aufgeführten Widersprüche zu den etablierten Fakten aufgelöst werden, während der
        erzählerische Zweck des Kapitels und seine wichtigsten Ereignisse erhalten bleiben.
        Gib NUR den korrigierten Text des Exposés aus — keine Überschriften, keine Erklärungen.
        Schreibe auf Deutsch.
        {PreWriteKeepDetails}
        """;

    public override string PreWriteFixUser(string establishedFacts, Chapter chapter, string contradictions) =>
        $"""
        ## Etablierte Fakten
        {establishedFacts}

        ## Ursprüngliches Kapitel-Exposé
        Kapitel {chapter.Number}: {chapter.Title}
        {chapter.Outline}

        ## Aufzulösende Widersprüche
        {contradictions}

        Schreibe das Exposé so um, dass alle obigen Widersprüche aufgelöst sind.
        """;

    public override string CanonProfilesLabel => "Figurenprofile (Kanon)";
    public override string PriorSynopsesLabel => "Exposés früherer Kapitel";
    public override string IntroducedCh(int n) => $"eingeführt Kap.{n}";
    public override string ResolvedCh(int n) => $"aufgelöst Kap.{n}";

    // ══ Quality check ══════════════════════════════════════════════════════════

    public override string CheckerPerChapterFocus(Chapter chapter) =>
        "\nWICHTIG: Melde KEINE Probleme, die nur zwischen früheren Kapiteln bestehen. " +
        $"Konzentriere dich nur auf Kontinuitäts- oder Stilprobleme, die Kapitel {chapter.Number} (\"{chapter.Title}\") einführt.";

    public override string SummaryLabel => "Zusammenfassung";
    public override string ContentExcerptLabel => "Textauszug";
    public override string DetailedPassagesHeading => "## Ausführliche Passagen (für die Prüfung nachgeschlagen)";

    public override string CheckerChapterUser(
        Chapter current, IReadOnlyList<Chapter> previousChapters, string structuredContext, string ragContext)
    {
        var prevSynopsis = previousChapters.Count > 0
            ? string.Join("\n\n", previousChapters.Select(c => ChapterDigest(c, 600)))
            : "(Noch keine vorangehenden Kapitel.)";

        var currentExcerpt =
            $"Kapitel {current.Number}: {current.Title}\n" +
            $"Exposé: {current.Outline}\n" +
            "Text (jede Zeile beginnt mit ihrer Zeilennummer ab 1 — nimm das Präfix \"N | \" NICHT in originalText auf):\n" +
            NumberLines(current.Content ?? string.Empty);

        return $"""
            Prüfe Kapitel {current.Number} ("{current.Title}") auf Kontinuitätsprobleme.
            Melde KEINE Probleme zwischen den vorangehenden Kapiteln — nur solche, die dieses Kapitel einführt.
            {CheckerContextSections(structuredContext, ragContext)}
            ## Vorangehende Kapitel (etablierte Fakten)
            {prevSynopsis}

            ## Zu prüfendes Kapitel
            {currentExcerpt}
            """;
    }

    public override string CheckerFullUser(IReadOnlyList<Chapter> chapters, string structuredContext, string ragContext)
    {
        var synopsis = string.Join("\n\n", chapters.Select(c => ChapterDigest(c, 800)));
        return $"""
            Prüfe diese Kapitel auf Kontinuitäts- und Stilprobleme.
            {CheckerContextSections(structuredContext, ragContext)}
            ## Kapitelzusammenfassungen
            {synopsis}
            """;
    }

    // ══ Illustrations ══════════════════════════════════════════════════════════

    public override string NoNegativesRule =>
        """
        Verlass dich nicht auf Negativ-Prompts — das Bildmodell ignoriert sie womöglich ganz. Jeder Prompt muss allein
        das richtige Bild erzeugen: Beschreibe, was DA IST, statt was nicht da ist ("an empty street at dawn",
        nicht "no people"; "clean-shaven", nicht "no beard"; "a plain grey backdrop", nicht "no clutter"), und erwähne
        ein unerwünschtes Element nie in einem Prompt, nicht einmal, um es auszuschließen. Ein Negativ-Prompt ist höchstens eine optionale
        zusätzliche Absicherung und darf leer bleiben.
        """;

    public override string VisualContinuityRule =>
        """
        Visuelle Kontinuität — alles, was auf mehr als einem Bild erscheinen kann, muss jedes Mal genau gleich aussehen:
        - Führe in "assets" jedes wiederkehrende Requisit, Outfit, jeden Ort, jedes Wesen oder Fahrzeug auf, das das Bild zeigt. Bei einem
          bereits registrierten übernimm Namen und Beschreibung exakt. Gib einem neuen einen kurzen eindeutigen Namen
          und schreibe seine kanonische Beschreibung: konkrete englische Prosa zu Form, Größe, Materialien, Farben,
          Markierungen und Zustand — kein Kunststil, keine Handlung, keine Umgebung. Outfit-Beschreibungen beginnen mit
          "wearing". Von da an ist diese Beschreibung der einzige Wortlaut des Objekts.
        - Füge die Beschreibung jedes aufgeführten Objekts wörtlich in den Prompt ein.
        - Kleidung: Eine Figur trägt ihr übliches Outfit, sofern der Text nichts anderes sagt. Trägt sie
          etwas anderes, verwende (oder registriere) ein "outfit"-Objekt, das nach ihr benannt ist, z. B. "Mara — wedding gown",
          füge es anstelle ihres üblichen Outfits ein und behalte es auf jedem Bild dieses Abschnitts der Geschichte bei.
        - Halte Orte kontinuierlich: Ein Bild an einem bereits gezeigten Ort verwendet das Objekt dieses Ortes wieder — dieselbe
          Anordnung, Möblierung und Lichtquellen.
        """;

    public override string NegativePromptSupport(double cfg) => cfg <= 1.0
        ? "das Bildmodell ignoriert sie bei den aktuellen Einstellungen (CFG 1.0), sie haben also gar keine Wirkung. " +
          "Lass sie leer oder halte sie minimal; alles muss über den Prompt erreicht werden."
        : "das Bildmodell wendet sie an, aber nur schwach — nutze sie als optionale zusätzliche Absicherung.";

    public override string VisualStyleUnset => "nicht festgelegt — wähle einen, der zu Genre und Ton passt";
    public override string NoCharacterVisuals => "(noch keine visuellen Beschreibungen der Figuren)";
    public override string UsualOutfitAsset(string name) => $" (übliches Outfit: Objekt \"{name}\")";

    public override string CharacterVisualsUser(Book book, IEnumerable<CharacterCard> characters, string otherVisuals)
    {
        var sb = new StringBuilder();
        foreach (var c in characters)
        {
            sb.AppendLine($"### {c.Name} ({c.Role})");
            if (!string.IsNullOrWhiteSpace(c.PhysicalDescription)) sb.AppendLine($"Aussehen: {c.PhysicalDescription}");
            if (!string.IsNullOrWhiteSpace(c.Personality)) sb.AppendLine($"Persönlichkeit: {c.Personality}");
            if (!string.IsNullOrWhiteSpace(c.Backstory)) sb.AppendLine($"Hintergrundgeschichte: {c.Backstory}");
            if (!string.IsNullOrWhiteSpace(c.Notes)) sb.AppendLine($"Notizen: {c.Notes}");
            sb.AppendLine();
        }
        return $"""
            Schreibe die kanonische visuelle Beschreibung jeder dieser Figuren aus "{book.Title}" ({book.Genre}).

            {sb.ToString().TrimEnd()}

            Visuelle Beschreibungen der anderen Figuren des Buches, zum Kontrast (gib diese nicht zurück):
            {otherVisuals}

            Gib ein JSON-Array mit einem Objekt pro obiger Figur zurück, jedes mit genau diesen Feldern:
              "name" (string — genau wie oben angegeben),
              "visualPrompt" (string — englische Prosa, die nur den Körper der Figur beschreibt: scheinbares Alter,
                Statur, Haut, Gesicht, Haare, Augen und bleibende Merkmale. Keine Kleidung, kein Name, kein Kunst-
                stil, keine Pose und kein Hintergrund. Sie wird wörtlich in jedes Bild eingefügt, das diese
                Figur zeigt — auch in ihr Referenzporträt, das für die ganze Besetzung dieselbe Komposition hat —,
                muss also für sich allein stehen und der Beschreibung der Figur treu sein),
              "usualOutfit" (string — englische Prosa, beginnend mit "wearing", die nur die Kleidung,
                Schuhe und Accessoires beschreibt, die die Figur gewöhnlich trägt: Kleidungsstücke, Schnitt, Materialien, Farben und
                Details. Das wird ihr Outfit auf jedem Bild, sofern die Geschichte sie nicht anders kleidet).
            {NoNegativesRule}
            WICHTIG: Gib NUR das rohe JSON-Array aus. Keine Markdown-Codeblöcke, keine Erklärung außerhalb des JSON.
            """;
    }

    public override string StyleSheetUser(Book book, StoryBible? bible, string brief) =>
        $"""
        Schreibe die Art Direction für alle Illustrationen von "{book.Title}" ({book.Genre}).
        Prämisse: {Premise(book)}
        {(bible is null ? "" : $"Schauplatz: {bible.SettingDescription}\nZeit: {bible.TimePeriod}\nTon & Stil: {bible.ToneAndStyle}")}
        Die Vorgaben des Autors zum visuellen Stil: {brief}

        Sie wird wörtlich jedem Bild des Buches hinzugefügt — Porträts, Cover und Szenen —, damit sie alle
        wie ein einheitlicher Satz desselben Künstlers aussehen.
        Gib ein JSON-Objekt mit genau diesen Feldern zurück:
          "style" (string — englische Prosa, die nur den Look beschreibt: Medium, Technik, Linie und Textur,
            Farbpalette, allgemeines Licht und Stimmung. Kein Motiv, keine Figuren, keine Komposition),
          "portraitFraming" (string — auf Englisch: die Komposition für das Referenzporträt jeder Figur, identisch
            für die ganze Besetzung: Bildausschnitt, Pose, Kamerawinkel, Hintergrund und Licht. Kein Aussehen, kein Kunststil),
          "negativePrompt" (string — auf Englisch: eine optionale zusätzliche Absicherung mit dem, was kein Bild enthalten soll; der
            Stil selbst muss jedes Bild auch ohne sie auf Kurs halten. Darf leer sein).
        {NoNegativesRule}
        WICHTIG: Gib NUR das rohe JSON-Objekt aus. Keine Markdown-Codeblöcke, keine Erklärung außerhalb des JSON.
        """;

    public override string ChapterIllustrationsUser(
        Book book, Chapter chapter, IReadOnlyList<string> paragraphs, string characterVisuals, string otherIllustrations,
        int imagesPerChapter = ImageGenDefaults.ImagesPerChapter, string? visualAssets = null,
        string? previousIllustrations = null) =>
        $"""
        Plane die Illustrationen für Kapitel {chapter.Number}: "{chapter.Title}" von "{book.Title}".
        Plane {imagesPerChapter} Illustration{(imagesPerChapter == 1 ? "" : "en")} für dieses Kapitel und wähle seine eindrücklichsten, entscheidenden Momente.
        Diese Zahl ist ein Richtwert, keine feste Grenze: Plane mehr, wenn das Kapitel sie wirklich braucht — etwa
        mehrere klar getrennte Wendepunkte, die {imagesPerChapter} Bild{(imagesPerChapter == 1 ? "" : "er")} nicht tragen können —, und weniger oder keine, wenn das
        Kapitel weniger Illustrierenswertes hat.
        Jedes Bild wird direkt nach dem Absatz platziert, den es illustriert.

        Kanonische visuelle Beschreibungen der Figuren (wörtlich in jeden Prompt übernehmen, der sie zeigt):
        {characterVisuals}

        Registrierte visuelle Objekte — wiederkehrende Requisiten, Outfits, Orte, Wesen und Fahrzeuge (Namen und
        Beschreibung wörtlich übernehmen, sobald ein Bild eines davon zeigt):
        {visualAssets ?? NoneYet}

        Die letzten Illustrationen vor diesem Kapitel (halte Outfits, Gegenstände und Orte mit ihnen kontinuierlich,
        sofern die Geschichte sie nicht verändert hat):
        {previousIllustrations ?? NoneLabel}

        Bereits für andere Kapitel geplante Illustrationen (wiederhole nicht dasselbe Bild):
        {otherIllustrations}

        Kapiteltext, Absätze nummeriert [N]:
        {NumberParagraphs(paragraphs)}

        Gib ein JSON-Objekt {"{"}"illustrations": [...]{"}"} zurück, dessen Elemente genau diese Felder in dieser Reihenfolge haben:
          "paragraphNumber" (integer — die [N] des Absatzes, auf den das Bild folgt),
          "anchorText" (string — eine kurze Wendung, exakt Zeichen für Zeichen aus diesem Absatz kopiert),
          "caption" (string — eine einzeilige Bildunterschrift auf Deutsch),
          "characters" (Array von Strings — Namen aller gezeigten Figuren),
          "focusCharacter" (string — Name der Figur, auf die sich das Bild konzentriert, oder leer),
          "assets" (Array von Objekten {"{"}"name", "kind", "description"{"}"} — jedes gezeigte wiederkehrende Objekt;
            kind ist eines von "object", "outfit", "location", "creature", "vehicle", "other"),
          "prompt" (string — der vollständige Bild-Prompt, auf Englisch),
          "negativePrompt" (string — optionale zusätzliche Absicherung, auf Englisch; darf leer sein),
          "orientation" ("portrait" | "landscape" | "square").
        {VisualContinuityRule}
        {NoNegativesRule}
        WICHTIG: Gib NUR das rohe JSON-Objekt aus. Keine Markdown-Codeblöcke, keine Erklärung außerhalb des JSON.
        """;

    public override string CoverUser(Book book, StoryBible? bible, string synopses, string characterVisuals,
        string? visualAssets = null) =>
        $"""
        Entwirf die Cover-Illustration von "{book.Title}" ({book.Genre}).
        Prämisse: {Premise(book)}
        {(bible is null ? "" : $"Themen: {bible.Themes}\nZeit: {bible.TimePeriod}")}

        Kapitel-Exposés:
        {synopses}

        Kanonische visuelle Beschreibungen der Figuren (wörtlich in den Prompt übernehmen für alle, die gezeigt werden):
        {characterVisuals}

        Registrierte visuelle Objekte — wiederkehrende Requisiten, Outfits, Orte, Wesen und Fahrzeuge (Namen und
        Beschreibung wörtlich übernehmen, sobald das Cover eines davon zeigt):
        {visualAssets ?? NoneYet}

        Ob das Cover den Titelschriftzug zeigt, entscheidest du; wenn ja, schreibe ihn exakt "{book.Title}".
        Gib ein JSON-Objekt mit genau diesen Feldern in dieser Reihenfolge zurück:
          "characters" (Array von Strings — Namen aller gezeigten Figuren),
          "focusCharacter" (string — Name der Figur, auf die sich das Cover konzentriert, oder leer),
          "assets" (Array von Objekten {"{"}"name", "kind", "description"{"}"} — jedes gezeigte wiederkehrende Objekt;
            kind ist eines von "object", "outfit", "location", "creature", "vehicle", "other"),
          "prompt" (string, auf Englisch), "negativePrompt" (string — optionale zusätzliche Absicherung, auf Englisch; darf leer sein),
          "orientation" ("portrait" | "landscape" | "square").
        {VisualContinuityRule}
        {NoNegativesRule}
        WICHTIG: Gib NUR das rohe JSON-Objekt aus. Keine Markdown-Codeblöcke, keine Erklärung außerhalb des JSON.
        """;

    // ══ RAG queries ════════════════════════════════════════════════════════════

    public override string RagCharacters(IReadOnlyList<string> characterNames) =>
        characterNames.Count > 0
            ? $"Figur Aussehen Beschreibung Persönlichkeit {string.Join(' ', characterNames)}"
            : "Figur Aussehen Beschreibung Persönlichkeit Vorgeschichte";

    public override string RagLocations(string outline) =>
        $"Ort Schauplatz Umgebung Beschreibung {outline}";

    public override string RagThreads(IReadOnlyList<string> threadNames, string outline) =>
        threadNames.Count > 0
            ? $"Handlungsstrang Ereignisse Vorausdeutung {string.Join(' ', threadNames)}"
            : $"Handlung Ereignisse Abfolge Vorausdeutung {outline}";


    public override IReadOnlyList<string> RagChecker =>
    [
        "Figur körperliche Beschreibung Aussehen Alter Name Vorgeschichte",
        "Zeitlinie Daten Vergangenheit Zukunft Abfolge der Ereignisse",
        "Ort Schauplatz Umgebung Beschreibung",
    ];
}
