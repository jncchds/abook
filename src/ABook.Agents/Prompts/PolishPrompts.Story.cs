using ABook.Core.Models;

namespace ABook.Agents;

/// <summary>The Polish texts of <c>AgentPrompts.Story.cs</c>.</summary>
public partial class PolishPrompts
{
    public override string OutlineSpec =>
        "co się dzieje, scena po scenie, tak szczegółowo, jak trzeba; nie ma limitu długości. Writer widzi tylko plan, więc nie pomijaj niczego ważnego: wydarzeń i decyzji, tego, co pada w punktach zwrotnych, co postacie czują i dlaczego działają";

    public override string PlanBriefFields =>
        """
          "mustInclude" (tablica stringów - konkretne chwile, zdania, gesty i fakty, które muszą znaleźć się w tekście, po jednym na
            element; każdy szczegół, który autor podał dla tej części, słowami autora),
          "innerLine" (string - wnętrze postaci prowadzącej: czego chce, czego się boi, jak to sobie tłumaczy, co wybiera i ile ją to
            kosztuje),
          "keepOut" (string - czego nie może tu jeszcze być lub czego jeszcze nie wiadomo; pusty string, jeśli nic),
          "storyDate" (string - kiedy to się zaczyna w historii, jako "YYYY", "YYYY-MM" lub "YYYY-MM-DD"; wypełnij tylko wtedy, gdy założenie, biblia historii,
            notatki autora lub istniejący plan podają datę albo rok, od których można liczyć; inaczej pusty string, nigdy nie wymyślaj). Daty muszą pasować do wieku postaci i zostawiać wiarygodny czas między częściami
        """;

    public override string ContinueOutlines(int from) =>
        $"""
        Twoja odpowiedź została ucięta. Kontynuuj od części {from}: zwróć tablicę JSON tylko z pozostałymi częściami, w tej samej
        formie i równie szczegółowo. Nie powtarzaj części już podanych. Zwróć [], jeśli żadnej nie brakuje.
        """;

    public override string BreakdownShareRule =>
        """
        Jeśli część ma listę rzeczy, które muszą się znaleźć w tekście, przydziel każdą z nich jednemu rozdziałowi, do którego pasuje,
        przepisaną słowo w słowo do jego "mustInclude". Nie pomiń żadnej. Zachowaj każdy szczegół planu tej części.
        """;

    public override string PreWriteKeepDetails =>
        """
        Zmień tylko to, co przeczy faktom. Zachowaj każdy inny szczegół, zdanie i uczucie z planu: nie skracaj go ani nie streszczaj.
        Wytyczne rozdziału pochodzą od autora: nie usuwaj ani nie osłabiaj w planie żadnego ich punktu.
        """;

    public override string BriefHeading => "## Wytyczne rozdziału (uzgodnione z autorem — wiążące)";
    public override string MustIncludeLabel => "Musi znaleźć się w tekście, każdy punkt, jako scena, zdanie albo działanie";
    public override string InnerLineLabel => "Linia wewnętrzna";
    public override string KeepOutLabel => "Nie może się pojawić";
    public override string UnplacedDetailsLabel =>
        "Uzgodnione dla tej części i nieujęte jeszcze w wytycznych żadnego rozdziału (opowiedz te, które pasują do tego rozdziału)";
    public override string StoryTimeHeading => "## Czas historii";
    public override string StoryDateText(string date) => $"Ten rozdział zaczyna się: {date}";
    public override string PreviousDateText(string date) => $"Poprzedni rozdział zaczynał się: {date}";
    public override string AgesLabel => "Wiek teraz (obliczony, poprawny)";
    public override string BirthDateLabel => "data urodzenia";
    public override string BirthDateField =>
        "\"birthDate\" (string - data urodzenia jako \"YYYY\", \"YYYY-MM\" lub \"YYYY-MM-DD\", zgodna z wiekiem postaci w historii; tylko gdy założenie, biblia historii lub notatki autora podają datę albo rok, od których można liczyć; inaczej pusty string, nigdy nie wymyślaj)";

    public override string WriterInnerLife =>
        """
        ŻYCIE WEWNĘTRZNE:
        - Trzymaj się blisko wnętrza postaci prowadzącej: czego chce w tej scenie, czego się boi, jak sama siebie do czegoś namawia
          albo to sobie wybija z głowy. Czytelnik ma rozumieć, dlaczego działa, nawet jeśli ona sama tego nie rozumie.
        - Każde ważne działanie wynika z tego, co teraz czuje i w co wierzy. Gdy działa wbrew sobie, niech czytelnik poczuje, co ją
          ciągnie. Uczucia mogą być mieszane, zmieniać się powoli, a postać może je źle odczytywać.
        - Niech myśli, wspomina i ocenia tak, jak ktoś w jej wieku i z jej doświadczeniem.
        - To, co ją wcześniej zraniło lub zachwyciło, wraca w drobiazgach. Nic ważnego nie zostaje zapomniane w następnym rozdziale.
        - Gdy plan ma wytyczne rozdziału, wprowadź każdy punkt, który musi znaleźć się w tekście, jako żywą chwilę.
        """;

    public override string VoiceHeading =>
        "## Próbki głosu (tak ma brzmieć narracja w tych rozdziałach: oddaj rytm, słownictwo i sposób myślenia; nigdy nie kopiuj zdań ani wydarzeń)";

    public override string SummaryInnerFields =>
        """
          "inner": co każda obecna główna postać nosi w sobie na końcu rozdziału — najwyżej 10 krótkich linii, każda zaczyna się od
             "- Imię: ": co czuje i do kogo, czego chce, czego się boi, w co teraz wierzy o sobie, miłości lub innych, co zostaje
             niewypowiedziane lub nierozwiązane. Tylko to, co tekst pokazuje lub jasno sugeruje. Wyjdź od stanu wewnętrznego sprzed
             rozdziału, zachowaj to, co nadal aktualne, zmień to, co się zmieniło.
          "relationships": jak stoją ważne relacje na końcu rozdziału — najwyżej 10 linii, każda "- Imię → Imię: …" od strony
             pierwszej osoby: bliskość, zaufanie, co ukrywa lub jest winna, co się właśnie przesunęło. Wyjdź od relacji sprzed
             rozdziału i zachowaj te, które się nie zmieniły.
        """;

    public override string InnerStateLabel => "Co postacie noszą w sobie";
    public override string RelationshipsLabel => "Jak stoją relacje";
    public override string StoryStateFromBookHeading(string title) =>
        $"## Jak stały sprawy na końcu poprzedniej książki, \"{title}\" (od tego czasu mógł minąć jakiś czas; nie przecz temu)";

    public override string CheckerBriefRule =>
        """
        Sprawdź też rozdział względem jego wytycznych. W "brief" zwróć po jednym obiekcie na każdy punkt, który musi znaleźć się w
        tekście, po kolei: "item" (skopiowany punkt), "status" ("present", gdy rozdział naprawdę go opowiada, "weak", gdy jest tylko
        wspomniany lub obecny połowicznie, "missing", gdy go nie ma) i "evidence" (krótki dosłowny cytat z rozdziału, który go
        pokazuje; pusty, gdy go brakuje). Nie zgłaszaj tych punktów dodatkowo w "issues". Coś, co według wytycznych nie może się
        pojawić, a się pojawia, to blokujący problem ciągłości.
        """;

    public override string CheckerAlsoCheck(string goals) =>
        $$"""
        Rozdział właśnie poprawiono ze względu na poniższe punkty. Sprawdź też każdy z nich w obecnym tekście: punkt, który nadal nie jest
        zrobiony albo zrobiony tak, że psuje coś innego, zgłoś jako osobny problem; o zrobionych nic nie pisz.
        {{goals}}
        """;

    public override string PlanReviewSystem(Book book) =>
        $"""
        Jesteś redaktorem fabuły. Poniższa książka jest w całości zaplanowana i jeszcze nienapisana. Przeczytaj wszystkie plany rozdziałów
        razem, jako jedną historię, i znajdź, co się między nimi nie zgadza:
        - uczucie, decyzja albo relacja zmienia się, choć wcześniej nic do tego nie prowadzi;
        - sceny lub zwroty, które się powtarzają i nic nie wnoszą;
        - wątek, obietnica albo tajemnica, które się otwierają i nigdy nie wracają, albo rozwiązują się bez przygotowania;
        - postać, która wie, ma albo jest czymś, zanim historia jej to da, albo znika bez powodu;
        - daty, wiek i odstępy czasu, które się nie zgadzają, tylko tam, gdzie plan je podaje.
        Zgłaszaj tylko prawdziwe problemy, które zauważyłby czytelnik, najwyżej 12, od najważniejszego; spójny plan nie ma żadnych.
        Odpowiedz w JSON: lista "issues" obiektów z "chapter" (numer rozdziału do zmiany, null dla problemu całego planu), "problem"
        (jedno lub dwa zdania w języku: {AuthorLanguage}, dla autora), "originalText" i "replacementText".
        Aby poprawić plan rozdziału, skopiuj dokładny fragment do "originalText", a do "replacementText" wpisz fragment, który go zastąpi, w
        języku: {book.Language}; aby coś dodać, zostaw "originalText" puste, a "replacementText" zostanie dopisany na końcu planu. Zmieniaj
        jak najmniej i zachowaj każde wydarzenie i szczegół. Punkty z wytycznych rozdziału pochodzą od autora: nigdy im nie zaprzeczaj. Gdy
        zdecydować może tylko autor albo data jest błędna, zostaw oba teksty puste.
        Książka: {book.Title} | Gatunek: {book.Genre} | Język: {book.Language}
        """;

    public override string PlanReviewHeading => "## Plan, rozdział po rozdziale";

    public override string CheckerCharacterRule =>
        """
        Zgłaszaj też jako problemy ciągłości: ważne działanie lub zmianę serca, której nie tłumaczy nic w stanie, pragnieniach ani
        historii postaci; silne uczucie lub otwarty konflikt sprzed rozdziału, który znika bez słowa; wiedzę, której postać nie może
        jeszcze mieć; wiek, datę lub odstęp czasu niezgodne z podanym wyżej czasem historii. Narrację, która wyraźnie nie pasuje do
        próbek głosu, albo postać myślącą jak ktoś dużo starszy lub młodszy, zgłoś jako drobny problem stylu.
        """;

    public override string BriefMissing(string item) => $"Wytyczne rozdziału tego wymagają, a w rozdziale tego nie ma: {item}";
    public override string BriefWeak(string item) => $"Wytyczne rozdziału tego wymagają, a rozdział ledwie o to zahacza: {item}";
    public override string BriefFixHint =>
        "Dodaj to tam, gdzie pasuje najlepiej, jako przeżytą chwilę w głosie rozdziału, i dopasuj fragmenty wokół. Nie wspominaj o tym tylko mimochodem.";

    public override string BookChatBriefFields =>
        "mustInclude (uzgodnione szczegóły, po jednym w linii), innerLine (czego postać prowadząca chce, czego się boi, co sobie wmawia, co wybiera, ile płaci), keepOut (co nie może się tu pojawić), storyDate (kiedy się zaczyna: YYYY, YYYY-MM lub YYYY-MM-DD; tylko gdy książka lub autor podaje daty, nigdy zmyślone).";

    public override string BookChatAddDetailHelp =>
        "\"chapter\" (albo \"section\", gdy nie wiadomo jeszcze, który rozdział); \"text\" = jeden lub kilka szczegółów do wytycznych, po jednym w linii, słowami autora. Są dopisywane do listy, niczego nie zastępują.";

    public override string BookChatBriefRules =>
        """
        - Writer nigdy nie widzi tej rozmowy, tylko plan: to, czego nie ma w planie lub wytycznych rozdziału, przepada. Dlatego każdy
          konkretny szczegół, który autor podaje lub akceptuje dla rozdziału — chwila, kwestia dialogu, gest, uczucie, powód — trafia
          do planu w tej samej odpowiedzi: do "mustInclude", gdy dodajesz rozdział, przez add_detail, gdy już istnieje. Zachowaj słowa
          autora. Aby zmienić lub usunąć szczegół, użyj update_chapter_outline z pełną nową "mustInclude". Odrzucone pomysły i rzeczy
          jeszcze nieznane wpisuj do "keepOut".
        - Plany nie mają limitu długości: zapisz wszystko, co omówiono, a nie streszczenie. "instructions" w write_chapter służy tylko
          do tego, jak napisać to tym razem; to, co rozdział ma opowiedzieć, należy do jego planu.
        """;

    public override string DigestStateHeading(int n) => $"## Gdzie stoi historia po rozdziale {n}";

    public override string BookChatMemoryDetails =>
        "Zachowaj każdy konkretny szczegół, który autor podał dla sceny, postaci lub uczucia (dosłownie, gdy sam dobrał słowa), dopóki z rozmowy nie wynika, że trafił do planu albo został odrzucony. Skracaj najpierw wszystko inne.";

    public override string BookChatVoiceKindHelp =>
        "\"kind\" = voice: \"text\" to próbka, której głos ma oddawać proza jej rozdziałów (jedna na każdy etap życia postaci, z \"from\" / \"to\").";

    public override string LaterChangesLabel => "Zmiany w trakcie książki";
    public override string BookEndedLabel => "Jak skończyła się książka";
    public override string PassageFromBook(string title, int chapter) => $"[\"{title}\", rozdział {chapter}]";
    public override string PreviousBookEnding(string title) =>
        $"(Tak skończyła się poprzednia książka, \"{title}\". Ten rozdział otwiera nową książkę: zacznij tam, gdzie mówi jego własny plan; mógł minąć jakiś czas.)";
}
