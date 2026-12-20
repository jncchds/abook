using ABook.Core.Models;

namespace ABook.Agents;

/// <summary>The German texts of <c>AgentPrompts.Story.cs</c>.</summary>
public partial class GermanPrompts
{
    public override string OutlineSpec =>
        "was geschieht, Szene für Szene, so ausführlich wie nötig; es gibt keine Längenbegrenzung. Der Writer sieht nur den Plan, lass also nichts Wichtiges weg: die Ereignisse und Entscheidungen, was an den Wendepunkten gesagt wird, was die Figuren fühlen und warum sie handeln";

    public override string PlanBriefFields =>
        """
          "mustInclude" (Array von Strings - die konkreten Momente, Sätze, Gesten und Tatsachen, die im Text stehen müssen, je
            Eintrag eine; jedes Detail, das der Autor für diesen Teil genannt hat, in den Worten des Autors),
          "innerLine" (string - im Inneren der Perspektivfigur: was sie will, was sie fürchtet, wie sie es sich selbst erklärt,
            wofür sie sich entscheidet und was es sie kostet),
          "keepOut" (string - was hier noch nicht vorkommen oder bekannt sein darf; leerer String, falls nichts),
          "storyDate" (string - wann es in der Geschichte beginnt, als "YYYY", "YYYY-MM" oder "YYYY-MM-DD"; nur ausfüllen, wenn Prämisse, Story-Bibel, Notizen des Autors oder der
            vorhandene Plan ein Datum oder Jahr nennen, von dem aus man rechnen kann; sonst leerer String, nie eines erfinden). Die Daten müssen zum Alter der Figuren passen und glaubhaft Zeit zwischen den Teilen lassen
        """;

    public override string ContinueOutlines(int from) =>
        $"""
        Deine Antwort wurde abgeschnitten. Mach mit Teil {from} weiter: Gib ein JSON-Array nur mit den restlichen Teilen zurück,
        in derselben Form und ebenso ausführlich. Wiederhole die schon gegebenen Teile nicht. Gib [] zurück, wenn keiner mehr fehlt.
        """;

    public override string BreakdownShareRule =>
        """
        Hat der Teil eine Liste mit Punkten, die vorkommen müssen, gib jeden Punkt dem einen Kapitel, in das er gehört, Wort für
        Wort in dessen "mustInclude" übernommen. Lass keinen aus. Behalte jedes Detail des Exposés des Teils.
        """;

    public override string PreWriteKeepDetails =>
        """
        Ändere nur, was den Tatsachen widerspricht. Behalte jedes andere Detail, jeden Satz und jedes Gefühl des Exposés: kürze es
        nicht und fasse es nicht zusammen. Die Vorgaben für das Kapitel stammen vom Autor: lass keinen ihrer Punkte im Exposé weg
        und schwäche keinen ab.
        """;

    public override string BriefHeading => "## Vorgaben für dieses Kapitel (mit dem Autor vereinbart — verbindlich)";
    public override string MustIncludeLabel => "Muss im Text stehen, jeder einzelne Punkt, als Szene, Satz oder Handlung";
    public override string InnerLineLabel => "Innere Linie";
    public override string KeepOutLabel => "Darf nicht vorkommen";
    public override string UnplacedDetailsLabel =>
        "Für diesen Teil vereinbart und noch in keiner Kapitelvorgabe (erzähle davon, was in dieses Kapitel gehört)";
    public override string StoryTimeHeading => "## Zeit der Geschichte";
    public override string StoryDateText(string date) => $"Dieses Kapitel beginnt: {date}";
    public override string PreviousDateText(string date) => $"Das Kapitel davor begann: {date}";
    public override string AgesLabel => "Alter jetzt (berechnet, korrekt)";
    public override string BirthDateLabel => "geboren";
    public override string BirthDateField =>
        "\"birthDate\" (string - das Geburtsdatum als \"YYYY\", \"YYYY-MM\" oder \"YYYY-MM-DD\", passend zum Alter, das die Geschichte der Figur gibt; nur, wenn Prämisse, Story-Bibel oder Notizen des Autors ein Datum oder Jahr nennen, von dem aus man rechnen kann; sonst leerer String, nie eines erfinden)";

    public override string WriterInnerLife =>
        """
        INNENLEBEN:
        - Bleib ganz nah im Inneren der Perspektivfigur: was sie in dieser Szene will, wovor sie Angst hat, wie sie es sich ein-
          oder ausredet. Die Leser sollen verstehen, warum sie handelt, auch wenn die Figur selbst es nicht versteht.
        - Jede wichtige Handlung folgt aus dem, was sie jetzt fühlt und glaubt. Handelt sie gegen ihr eigenes Interesse, lass die
          Leser den Sog spüren. Gefühle dürfen gemischt sein, sich langsam ändern und von der Figur auch falsch gedeutet werden.
        - Lass sie so denken, sich erinnern und urteilen, wie es jemand in ihrem Alter und mit ihrer Erfahrung tut.
        - Was sie früher verletzt oder beglückt hat, kehrt in Kleinigkeiten wieder. Nichts Wichtiges ist im nächsten Kapitel vergessen.
        - Hat der Plan Vorgaben für das Kapitel, bring jeden Punkt, der im Text stehen muss, als lebendigen Moment ins Kapitel.
        """;

    public override string VoiceHeading =>
        "## Stimmproben (so soll die Erzählung in diesen Kapiteln klingen: triff Rhythmus, Wortschatz und Denkweise; übernimm nie die Sätze oder Ereignisse)";

    public override string SummaryInnerFields =>
        """
          "inner": was jede anwesende Hauptfigur am Ende des Kapitels in sich trägt — höchstens 10 kurze Zeilen, jede beginnt mit
             "- Name: ": was sie fühlt und für wen, was sie will, was sie fürchtet, was sie jetzt über sich, die Liebe oder andere
             glaubt, was ungesagt oder ungelöst bleibt. Nur, was der Text zeigt oder klar nahelegt. Geh vom inneren Stand vor dem
             Kapitel aus, behalte, was noch gilt, ändere, was sich geändert hat.
          "relationships": wie die wichtigen Beziehungen am Ende des Kapitels stehen — höchstens 10 Zeilen, jede
             "- Name → Name: …" aus Sicht der ersten Person: Nähe, Vertrauen, was sie verbirgt oder schuldet, was sich gerade
             verschoben hat. Geh von den Beziehungen vor dem Kapitel aus und behalte die, die noch so stehen.
        """;

    public override string InnerStateLabel => "Was die Figuren in sich tragen";
    public override string RelationshipsLabel => "Wie die Beziehungen stehen";
    public override string StoryStateFromBookHeading(string title) =>
        $"## Wie die Dinge am Ende des vorigen Buches \"{title}\" standen (seither kann Zeit vergangen sein; widersprich dem nicht)";

    public override string CheckerBriefRule =>
        """
        Prüfe das Kapitel auch gegen seine Vorgaben. Gib in "brief" je Punkt, der im Text stehen muss, ein Objekt zurück, der Reihe
        nach: "item" (der Punkt, kopiert), "status" ("present", wenn das Kapitel ihn wirklich erzählt, "weak", wenn er nur erwähnt
        oder halb da ist, "missing", wenn er fehlt) und "evidence" (ein kurzes wörtliches Zitat aus dem Kapitel, das ihn zeigt; leer,
        wenn er fehlt). Melde diese Punkte nicht zusätzlich unter "issues". Etwas, das laut Vorgaben nicht vorkommen darf und doch
        vorkommt, ist ein blockierendes Kontinuitätsproblem.
        """;

    public override string CheckerAlsoCheck(string goals) =>
        $$"""
        Das Kapitel wurde gerade wegen der folgenden Punkte überarbeitet. Prüfe auch jeden davon im jetzigen Text: Melde einen Punkt, der
        noch nicht umgesetzt ist oder bei der Umsetzung etwas anderes kaputt macht, als eigenen Befund; zu erledigten Punkten sag nichts.
        {{goals}}
        """;

    public override string PlanReviewSystem(Book book) =>
        $"""
        Du bist Story-Redakteur. Das Buch unten ist fertig geplant und noch nicht geschrieben. Lies alle Kapitel-Exposés zusammen, als eine
        Geschichte, und finde, was zwischen ihnen nicht stimmt:
        - ein Gefühl, eine Entscheidung oder eine Beziehung ändert sich, ohne dass vorher etwas gezeigt wird, das dahin führt;
        - Szenen oder Wendungen, die einander wiederholen, ohne etwas hinzuzufügen;
        - ein Handlungsstrang, Versprechen oder Geheimnis, das eröffnet wird und nie wiederkehrt oder unvorbereitet aufgelöst wird;
        - eine Figur, die etwas weiß, hat oder ist, bevor die Geschichte es ihr gibt, oder die grundlos verschwindet;
        - Daten, Alter und Zeitspannen, die nicht passen, nur wo der Plan welche nennt.
        Melde nur echte Probleme, die Lesern auffallen würden, höchstens 12, das wichtigste zuerst; ein stimmiger Plan hat keine.
        Antworte mit JSON: einer Liste "issues" von Objekten mit "chapter" (Nummer des zu ändernden Kapitels, null bei einem Problem des
        ganzen Plans), "problem" (ein oder zwei Sätze auf {AuthorLanguage}, für den Autor), "originalText" und "replacementText".
        Um ein Exposé zu korrigieren, kopiere eine genaue Passage daraus nach "originalText" und schreibe die Passage, die an ihre Stelle
        tritt, auf {book.Language} nach "replacementText"; um etwas hinzuzufügen, lass "originalText" leer, dann wird "replacementText" am
        Ende des Exposés angefügt. Ändere so wenig wie nötig und behalte jedes Ereignis und Detail. Die Punkte in den Vorgaben eines Kapitels
        stammen vom Autor: Widersprich ihnen nie. Wenn nur der Autor entscheiden kann oder ein Datum falsch ist, lass beide Texte leer.
        Buch: {book.Title} | Genre: {book.Genre} | Sprache: {book.Language}
        """;

    public override string PlanReviewHeading => "## Der Plan, Kapitel für Kapitel";

    public override string CheckerCharacterRule =>
        """
        Melde als Kontinuitätsprobleme auch: eine wichtige Handlung oder einen Sinneswandel, den nichts im Zustand, in den Wünschen
        oder der Geschichte der Figur erklärt; ein starkes Gefühl oder einen offenen Konflikt von vorher, der wortlos verschwindet;
        Wissen, das die Figur noch nicht haben kann; ein Alter, ein Datum oder eine Zeitspanne, die nicht zur oben angegebenen Zeit der
        Geschichte passt. Eine Erzählstimme, die klar nicht zu den Stimmproben passt, oder eine Figur, die viel älter oder jünger denkt,
        als sie ist, melde als kleines Stilproblem.
        """;

    public override string BriefMissing(string item) => $"Die Vorgaben verlangen das, und im Kapitel fehlt es: {item}";
    public override string BriefWeak(string item) => $"Die Vorgaben verlangen das, und das Kapitel streift es nur: {item}";
    public override string BriefFixHint =>
        "Füge es dort ein, wo es am besten passt, als erlebten Moment in der Stimme des Kapitels, und passe die Stellen darum herum an. Erwähne es nicht bloß.";

    public override string BookChatBriefFields =>
        "mustInclude (die vereinbarten Details, eins pro Zeile), innerLine (was die Perspektivfigur will, fürchtet, sich einredet, wofür sie sich entscheidet, was es kostet), keepOut (was hier nicht vorkommen darf), storyDate (wann es beginnt: YYYY, YYYY-MM oder YYYY-MM-DD; nur, wenn das Buch oder der Autor Daten nennt, nie erfunden).";

    public override string BookChatAddDetailHelp =>
        "\"chapter\" (oder \"section\", wenn das Kapitel noch nicht klar ist); \"text\" = ein oder mehrere Details für die Vorgaben, eins pro Zeile, in den Worten des Autors. Sie kommen zur Liste dazu, nichts wird ersetzt.";

    public override string BookChatBriefRules =>
        """
        - Der Writer sieht dieses Gespräch nie, nur den Plan: Was nicht im Exposé oder in den Vorgaben eines Kapitels steht, geht
          verloren. Darum kommt jedes konkrete Detail, das der Autor für ein Kapitel nennt oder dem er zustimmt — ein Moment, ein
          Satz im Dialog, eine Geste, ein Gefühl, ein Grund —, in derselben Antwort in den Plan: in "mustInclude", wenn du das Kapitel
          hinzufügst, mit add_detail, wenn es schon da ist. Behalte den Wortlaut des Autors. Um ein Detail zu ändern oder zu
          streichen, nimm update_chapter_outline mit der vollständigen neuen "mustInclude". Verworfene Ideen und noch Unbekanntes
          gehören in "keepOut".
        - Exposés haben keine Längenbegrenzung: schreib alles auf, was besprochen wurde, nicht eine Zusammenfassung davon. Nimm
          "instructions" von write_chapter nur dafür, wie es diesmal geschrieben werden soll; was das Kapitel erzählen muss, gehört in
          seinen Plan.
        """;

    public override string DigestStateHeading(int n) => $"## Wo die Geschichte nach Kapitel {n} steht";

    public override string BookChatMemoryDetails =>
        "Behalte jedes konkrete Detail, das der Autor für eine Szene, eine Figur oder ein Gefühl genannt hat (wörtlich, wo er die Worte gewählt hat), bis das Gespräch zeigt, dass es in einen Plan übernommen oder verworfen wurde. Kürze zuerst alles andere.";

    public override string BookChatVoiceKindHelp =>
        "\"kind\" = voice: \"text\" ist eine Probe, deren Stimme die Prosa ihrer Kapitel treffen soll (eine je Lebensabschnitt einer Figur, mit \"from\" / \"to\").";

    public override string LaterChangesLabel => "Im Lauf des Buches verändert";
    public override string BookEndedLabel => "Wie das Buch endete";
    public override string PassageFromBook(string title, int chapter) => $"[\"{title}\", Kapitel {chapter}]";
    public override string PreviousBookEnding(string title) =>
        $"(So endete das vorige Buch \"{title}\". Dieses Kapitel eröffnet ein neues Buch: beginne dort, wo sein eigener Plan es sagt, es kann Zeit vergangen sein.)";
}
