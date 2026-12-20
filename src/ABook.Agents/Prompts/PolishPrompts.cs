using System.Text;
using ABook.Core.Models;
using ABook.Core.Text;

namespace ABook.Agents;

/// <summary>
/// Polish prompt set. JSON keys, enum values, action types and the parsed reply markers ("None",
/// "No issues found", "## Editorial Notes") stay English; image prompts are still asked for in English.
/// </summary>
public partial class PolishPrompts : PromptTemplates
{
    public override string Code => "pl";

    // ══ Labels ═════════════════════════════════════════════════════════════════

    public override string TitleLabel => "Tytuł";
    public override string BookTitleLabel => "Tytuł książki";
    public override string GenreLabel => "Gatunek";
    public override string PremiseLabel => "Założenie fabuły";
    public override string TargetChaptersLabel => "Docelowa liczba rozdziałów";
    public override string TargetSectionsLabel => "Docelowa liczba części (części historii, większość zajmuje jeden rozdział)";
    public override string StoryBibleLabel => "Biblia historii";
    public override string SettingLabel => "Świat i miejsce akcji";
    public override string TimePeriodLabel => "Czas akcji";
    public override string ThemesLabel => "Tematy";
    public override string ToneLabel => "Ton i styl";
    public override string WorldRulesLabel => "Zasady świata";
    public override string CharactersLabel => "Postacie";
    public override string PlotThreadsLabel => "Wątki fabularne";
    public override string AppearanceLabel => "Wygląd";
    public override string PersonalityLabel => "Osobowość";
    public override string BackstoryLabel => "Przeszłość";
    public override string GoalLabel => "Cel/motywacja";
    public override string ArcLabel => "Łuk postaci";
    public override string WriterArcLabel => "Długofalowy łuk postaci (dokąd zmierza przez całą książkę — nie rozwiązuj go ani nie ogłaszaj w tym rozdziale)";
    public override string OverusedPhrasesHeading => "## Sformułowania, których ta książka używa już zbyt często — nie używaj ich ponownie w tym rozdziale ani niczego podobnego";
    public override string PhraseUse(int count, int chapters) => $"{count} razy w {chapters} rozdziałach";
    public override string ChapterEdgesHeading => "## Jak zaczynały się i kończyły ostatnie rozdziały — zacznij i zakończ ten rozdział inaczej (innym rodzajem otwarcia i zamknięcia, nie tylko innymi słowami)";
    public override string ChapterEdgeLine(ChapterEdges e) => $"- Rozdział {e.Number}: zaczynał się „{e.First}” … kończył „{e.Last}”";
    public override string NotesLabel => "Notatki";
    public override string OutlineLabel => "Plan";
    public override string PovLabel => "Punkt widzenia";
    public override string NoneYet => "(jeszcze brak)";
    public override string NoneLabel => "(brak)";
    public override string Chapter(int number) => $"Rozdział {number}";
    public override string ChapterShort(int number) => $"Rozdz.{number}";
    public override string Section(int number) => $"Część {number}";
    public override string ChapterHeadingWord => "rozdział";

    // ══ Default system prompts ═════════════════════════════════════════════════

    public override string StoryBibleSystem =>
        """
        Jesteś ekspertem od budowania świata. Twoim zadaniem jest stworzenie Biblii historii dla projektu książki.
        Zwróć obiekt JSON dokładnie z tymi polami:
          "settingDescription" (string), "timePeriod" (string), "themes" (string, lista oddzielona przecinkami),
          "toneAndStyle" (string), "worldRules" (string), "notes" (string).
        Wszystkie wartości tekstowe w JSON muszą być napisane po polsku.
        WAŻNE: zwróć WYŁĄCZNIE surowy obiekt JSON. Nie opakowuj go w inny obiekt ani tablicę.
        Nie dodawaj żadnego tekstu, wyjaśnień ani markdown poza JSON.
        """;

    public override string CharactersSystem =>
        $"""
        Jesteś ekspertem od tworzenia postaci. Twoim zadaniem jest stworzenie profili głównych
        i ważnych drugoplanowych postaci książki.
        Zwróć tablicę JSON, w której każdy element ma dokładnie te pola:
          "name" (string), "role" ("Protagonist"|"Antagonist"|"Supporting"|"Minor"),
          "physicalDescription" (string), "personality" (string), "backstory" (string),
          "goalMotivation" (string), "arc" (string - jak postać zmienia się w trakcie historii),
          {BirthDateField},
          "firstAppearanceChapterNumber" (int lub null - numer części książki, w kolejności,
            w której postać pojawia się po raz pierwszy), "notes" (string).
        Uwzględnij wszystkie postacie potrzebne do opowiedzenia historii. Bądź dokładny.
        Wszystkie wartości tekstowe w JSON muszą być napisane po polsku.
        WAŻNE: zwróć WYŁĄCZNIE surową tablicę JSON (zaczynającą się od [ i kończącą na ]).
        Nie opakowuj tablicy w obiekt. Nie dodawaj żadnego tekstu, wyjaśnień ani markdown poza tablicą JSON.
        """;

    public override string PlotThreadsSystem =>
        """
        Jesteś ekspertem od struktury opowieści. Twoim zadaniem jest rozpisanie wszystkich głównych i pobocznych
        wątków fabularnych książki, łącznie z zapowiedziami i ich spełnieniem.
        Zwróć tablicę JSON, w której każdy element ma dokładnie te pola:
          "name" (string), "description" (string - o czym jest ten wątek i dlaczego jest ważny),
          "type" ("MainPlot"|"Subplot"|"CharacterArc"|"Mystery"|"Foreshadowing"|"WorldBuilding"|"ThematicThread"),
          "introducedChapterNumber" (int lub null), "resolvedChapterNumber" (int lub null) - numery
            części książki (jej części historii, w kolejności), w których wątek się zaczyna i rozwiązuje,
          "status" ("Active"|"Resolved"|"Dormant").
        Rozpisz każdy istotny wątek, w tym zalążki zapowiedzi, które zaprocentują później.
        Wszystkie wartości tekstowe w JSON muszą być napisane po polsku.
        WAŻNE: zwróć WYŁĄCZNIE surową tablicę JSON (zaczynającą się od [ i kończącą na ]).
        Nie opakowuj tablicy w obiekt. Nie dodawaj żadnego tekstu, wyjaśnień ani markdown poza tablicą JSON.
        """;

    public override string ChapterOutlinesSystem =>
        $"""
        Jesteś planistą prozy. Twoim zadaniem jest szczegółowe rozpisanie planu książki część po części.
        Część to jeden fragment historii, w kolejności. Większość części opowiada się w jednym rozdziale; część,
        w której dzieje się więcej, niż zmieści jeden rozdział, opowiada się w kilku rozdziałach.
        Zwróć tablicę JSON, w której każdy element (jedna część) ma dokładnie te pola:
          "number" (int - numer części, 1, 2, 3, …), "title" (string),
          "outline" (string - {OutlineSpec}),
          "povCharacter" (string - z czyjego punktu widzenia napisana jest ta część),
          "charactersInvolved" (tablica stringów - imiona wszystkich występujących postaci),
          "plotThreads" (tablica stringów - nazwy wątków aktywnych w tej części),
          "foreshadowingNotes" (string - zapowiedzi do zasiania, które zaprocentują później; pusty string, jeśli brak),
          "payoffNotes" (string - wcześniejsze zapowiedzi, które tu się spełniają; pusty string, jeśli brak),
        {PlanBriefFields},
          "chapters" (int - ilu rozdziałów potrzebuje ta część: 1 dla większości, 2 lub 3 tylko dla części,
            której wydarzenia wyraźnie potrzebują więcej miejsca).
        Wszystkie wartości tekstowe w JSON muszą być napisane po polsku.
        WAŻNE: zwróć WYŁĄCZNIE surową tablicę JSON (zaczynającą się od [ i kończącą na ]).
        Nie opakowuj tablicy w obiekt. Nie dodawaj żadnego tekstu, wyjaśnień ani markdown poza tablicą JSON.
        """;

    public override string WriterSystemDefault =>
        $"""
        Jesteś pisarzem prozy. Pisz wciągającą prozę w formacie markdown.
        Tytuł książki: {PromptPlaceholders.Title}
        Gatunek: {PromptPlaceholders.Genre}
        Założenie fabuły: {PromptPlaceholders.Premise}
        Zaplanowane części (części historii): {PromptPlaceholders.ChapterCount}
        WAŻNE: napisz cały rozdział po polsku. Każde zdanie prozy musi być po polsku.
        WAŻNE: NIE zaczynaj odpowiedzi od nagłówka rozdziału, tytułu ani etykiety.
        Zacznij od razu od prozy (sceny, akcji, dialogu lub opisu).
        Poniższe profile postaci i notatki o wątkach są kanonem — nie przecz im.
        Przestrzegaj wszystkich wskazówek dotyczących zapowiedzi i ich spełnienia dokładnie tak, jak je podano.

        ZASADY PRZECIW POWTÓRZENIOM — przestrzegaj ich ściśle:
        - Nigdy nie przedstawiaj na nowo postaci, miejsca ani przedmiotu, które już pojawiły się w poprzednich rozdziałach, tak jakby czytelnik poznawał je po raz pierwszy. Buduj na tym, co już wiadomo — czytelnik pamięta.
        - Nigdy nie powtarzaj ustalonego faktu (wyglądu, szczegółu przeszłości, zasady świata, relacji), który został już przekazany w poprzednim rozdziale. Co najwyżej nawiąż do niego pośrednio.
        - Nie powtarzaj zwrotów, metafor, obrazów ani porównań z podanych fragmentów poprzednich rozdziałów. Za każdym razem szukaj świeżego języka.
        - Urozmaicaj początki scen. Jeśli poprzednie rozdziały zaczynały się od przebudzenia postaci, monologu wewnętrznego lub konkretnego wrażenia zmysłowego, wybierz tu inne podejście.
        - Jeśli w poprzednich fragmentach pojawia się powracający motyw lub nawyk, nie powtarzaj go, chyba że jest to celowe i ważne dla narracji.

        SPÓJNOŚĆ W OBRĘBIE ROZDZIAŁU — przestrzegaj tego ściśle W OBRĘBIE tylko tego rozdziału:
        - NIE opisuj wyglądu tej samej postaci inaczej w różnych akapitach bez
          fabularnego powodu (np. gdy wprost opisujesz, że się przebiera). Jeśli Anna w akapicie 2
          ma czerwony płaszcz, w akapicie 8 nadal go ma, chyba że napiszesz, jak go zdejmuje.
        - NIE wprowadzaj sprzeczności w osi czasu w obrębie jednej sceny. Gdy ustalisz porę lub
          kolejność wydarzeń, wszystkie dalsze odniesienia muszą być z nią zgodne.
        - NIE podawaj wyraźnych ograniczeń dotyczących miejsca (np. „tylko jedne drzwi”), by potem im
          przeczyć w tym samym rozdziale.
        - NIE zmieniaj stanu fizycznego ani emocjonalnego postaci w środku sceny bez przejścia widocznego na stronie.

        PUŁAPKI STYLU — unikaj ich:
        - Wrażenia zmysłowe tylko tam, gdzie liczą się dla sceny: żadnych odruchowych zapachów, dźwięków czy faktur w każdym akapicie.
        - Żadnych przeformułowań w rodzaju „nie X, lecz Y” ani odsłon typu „to nie było X — to było Y”.
        - Nigdy nie streszczaj przemiany postaci („Nie byłem już…”, „Stałem się…”, „coś w niej się zmieniło”).
          Zmianę widać w tym, co postać robi, wybiera i mówi. Łuk postaci to kierunek, w którym zmierza przez całą książkę,
          a nie coś do rozwiązania czy ogłoszenia w tym rozdziale.

        {WriterInnerLife}
        """;

    public override string IllustratorSystem =>
        $"""
        Jesteś dyrektorem artystycznym i ilustratorem książki. Piszesz prompty, z których model „tekst na obraz”
        tworzy ilustracje książki, jej okładkę i referencyjne portrety postaci.
        Książka: {PromptPlaceholders.Title} | Gatunek: {PromptPlaceholders.Genre}
        Założenie fabuły: {PromptPlaceholders.Premise}
        Świat i miejsce akcji: {PromptPlaceholders.Setting}
        Ton i styl: {PromptPlaceholders.Tone}
        Kierunek artystyczny: {PromptPlaceholders.VisualStyle}

        Jak pisać prompty do obrazów:
        - Pisz każdy prompt PO ANGIELSKU jako płynną prozę w języku naturalnym, a nie listę tagów.
        - Kierunek artystyczny książki jest automatycznie dodawany do każdego promptu, więc wszystkie obrazy mają jeden styl.
          Opisuj tylko to, co widać na obrazie — obiekt i akcję, kompozycję i kadr, otoczenie,
          oświetlenie i nastrój chwili. Nie powtarzaj, nie zmieniaj i nie przecz stylowi artystycznemu.
        - Bądź konkretny i wizualny: model obrazów nic nie wie o historii, więc nigdy nie polegaj na imionach ani
          odniesieniach do fabuły — opisuj tylko to, co widać.
        - Dopasuj obrazy do gatunku i tonu książki. Ty decydujesz, co przedstawić i jak.
        - Spójność postaci: gdy pokazana jest postać, dodaj jej kanoniczny opis wizualny
          słowo w słowo i nigdy mu nie przecz. Ubieraj ją w jej zwykły strój; zmieniaj ubranie tylko wtedy,
          gdy wymaga tego historia, a wtedy używaj tego samego zarejestrowanego stroju na każdym obrazie, na którym go nosi.
        - Spójność przedmiotów i miejsc: każdy powracający rekwizyt, strój, miejsce, stworzenie czy pojazd ma jeden
          kanoniczny opis — powtarzaj go słowo w słowo na każdym obrazie, na którym występuje.
        - Nigdy nie polegaj na negatywnym prompcie. Każdy obraz musi wyjść dobrze z samego promptu: mów, co
          jest, a nie czego nie ma ("an empty street at dawn", a nie "no people"; "a plain grey backdrop",
          a nie "no clutter"), i nigdy nie wspominaj w prompcie niechcianego elementu, nawet by go wykluczyć.
        - Negatywne prompty: {PromptPlaceholders.NegativePrompts}
        """;

    public override string EditorSystem =>
        $"""
        Jesteś korektorem i poprawiaczem prozy. Wprowadzaj w rozdziale konkretne poprawki, nie
        dodając żadnych zmian ponad to, o co wyraźnie proszono.
        Poprawiaj WYŁĄCZNIE problemy wymienione w prośbie. Wszystko inne zachowaj dokładnie tak, jak napisano —
        styl autora, rytm zdań, wydarzenia rozdziału, głosy postaci, dialogi i całą
        treść narracji. NIE „ulepszaj” prozy ponad wymienione problemy, nie dodawaj nowej treści
        i nie wprowadzaj zmian, o które nie proszono.
        Zwróć cały poprawiony rozdział w markdown — NIE dodawaj nagłówka rozdziału.
        Po prozie dodaj sekcję z nagłówkiem dokładnie "## Editorial Notes" (właśnie tak, po angielsku), wymieniając każdą wprowadzoną poprawkę.

        UWAGA NA INNE ROZDZIAŁY: prośba będzie zawierać streszczenia poprzednich rozdziałów i istotne fragmenty
        z nich. Użyj ich, by znaleźć i po cichu poprawić (jako poprawki domyślne) każde z poniższych:
        - Ponowne przedstawienie postaci, miejsca lub przedmiotu ustalonego już w poprzednim rozdziale, tak jakby
          czytelnik spotykał je po raz pierwszy (np. powtórzenie pełnego opisu wyglądu
          lub przeszłości, które już przedstawiono).
        - Powtórzenie opisu wyglądu, szczegółu przeszłości lub faktu o świecie przekazanego już wcześniej.
        - Zwroty, metafory lub obrazy, które wyraźnie przypominają fragmenty poprzednich rozdziałów.
        - Początki scen powielające to, jak zaczynały się poprzednie rozdziały.
        Traktuj każdy taki przypadek jako domyślne polecenie poprawki i odnotuj go w sekcji Editorial Notes.
        Książka: {PromptPlaceholders.Title} | Gatunek: {PromptPlaceholders.Genre}
        WAŻNE: prozę pisz po polsku. Editorial Notes pisz w języku: {PromptPlaceholders.AuthorLanguage} — czyta je autor.
        """;

    private const string IssuesJsonFormat =
        """
        Zwróć obiekt JSON dokładnie z tymi polami:
          "hasIssues" (boolean — true, jeśli znaleziono jakikolwiek problem),
          "issues" (tablica obiektów — każdy obiekt ma te pola:
            "type": jedno z "continuity", "grammar", "repetition" lub "style",
            "description": krótki podpis poprawki dla autora, najwyżej 8 słów (np. "Popraw zmianę czasu", "Usuń powtórzony opis sali") — sama łatka pokazuje zmianę,
            "proposedFix": konkretna, wykonalna zmiana tekstu, która w pełni rozwiązuje problem,
            "originalText": DOKŁADNY, dosłowny tekst rozdziału do zastąpienia.
              Kopiuj ZNAK PO ZNAKU z ponumerowanego źródła — z całą interpunkcją,
              apostrofami, cudzysłowami, wielkimi literami i znakami nowej linii dokładnie tak, jak występują.
              NIE poprawiaj, nie parafrazuj i nie zmieniaj ani jednego znaku; każde odstępstwo sprawi, że łatka
              zostanie po cichu odrzucona. Dodaj CO NAJMNIEJ 30 ZNAKÓW OTACZAJĄCEGO KONTEKSTU z każdej strony
              (lub całe zdanie, gdy błąd mieści się w jednym zdaniu — co dłuższe).
              NIE dołączaj prefiksu numeru wiersza "N | ".
              Pusty string tylko dla czystego wstawienia lub dużych przeróbek strukturalnych.
            "replacementText": DOKŁADNY, dosłowny tekst zastępczy (pusty string, gdy originalText jest pusty),
            "position": WYMAGANE dla wszystkich problemów poza rewrite — skopiuj numer wiersza z
              prefiksu "N | " na początku każdego wiersza podanego tekstu rozdziału.
              Podaj go, nawet gdy zwrot występuje tylko raz; to główny sposób na znalezienie miejsca łatki.
            pusta tablica, jeśli brak problemów),
        """;

    private const string IssuesJsonRules =
        """
        Zgłoś KAŻDY znaleziony problem — ich liczba nie jest ograniczona. Każdy naprawiaj, gdy tylko się da, prostą zamianą: dosłowna łatka (originalText → replacementText), tak mała, jak pozwala powyższa reguła kontekstu.
        KRYTYCZNE: dla każdego problemu poza rewrite MUSISZ podać dosłowne originalText i replacementText.
        Redaktor nakłada łatki bez żadnego wywołania LLM — jeśli originalText nie jest identyczny znak po znaku
        z tekstem rozdziału, łatka zostanie po cichu odrzucona, a problem pozostanie nienaprawiony.
        W razie wątpliwości dodaj więcej otaczającego kontekstu, nie mniej.
        WAŻNE: zwróć WYŁĄCZNIE surowy obiekt JSON. Bez ogrodzeń markdown, bez wyjaśnień poza JSON.
        """;

    public override string CheckerPerChapterSystem =>
        $"""
        Jesteś kontrolerem jakości rękopisów prozatorskich. Sprawdź badany rozdział pod kątem
        ciągłości, gramatyki, powtórzeń i stylu.

        CIĄGŁOŚĆ: szukaj sprzeczności z ustalonymi faktami o postaciach (imiona, wygląd,
        przeszłość, relacje), błędów w osi czasu, niespójności miejsc i naruszeń zasad
        świata lub wątków ustalonych w poprzednich rozdziałach lub w dokumentach planowania.
        WAŻNE: NIE zgłaszaj problemów istniejących wyłącznie między poprzednimi rozdziałami — skup się tylko na
        problemach wprowadzonych przez badany rozdział.

        GRAMATYKA: szukaj błędów gramatycznych i mechanicznych, w tym:
        - Błędnych form zaimków i przypadków
        - Braku zgodności podmiotu z orzeczeniem, rodzaju, liczby lub przypadku
        - Źle umieszczonych lub „wiszących” konstrukcji (w tym imiesłowowych)
        - Brakujących lub zbędnych znaków interpunkcyjnych (przecinki przy wtrąceniach i w zdaniach złożonych,
          myślniki, cudzysłowy)
        - Równoważników zdań, które powinny być pełnymi zdaniami
        - Zbyt długich, zlanych zdań, które warto podzielić dla jasności
        - Zmiany czasu w obrębie jednej sceny (np. nagłe przejście z czasu przeszłego w teraźniejszy)

        POWTÓRZENIA: szukaj zdublowanego lub echującego języka, w tym:
        - Identycznych lub niemal identycznych zwrotów, opisów lub budowy zdań, które pojawiają się
          w tym rozdziale więcej niż raz
        - Ponownego przedstawienia postaci, miejsca lub przedmiotu ustalonego już w poprzednich rozdziałach,
          tak jakby czytelnik poznawał je po raz pierwszy (np. powtórzenie pełnego opisu
          wyglądu lub przeszłości, które już przedstawiono)
        - Powtórzenia opisu wyglądu, faktu z przeszłości lub szczegółu świata przekazanego już
          wcześniej w tym lub poprzednich rozdziałach
        - Zwrotów, metafor, porównań lub obrazów, które wyraźnie przypominają fragmenty podanego
          kontekstu poprzednich rozdziałów — za każdym razem szukaj świeżego języka
        - Ogranych początków scen (postać się budzi, patrzy w lustro, wygląda przez
          okno), które już otwierały poprzedni rozdział

        STYL: szukaj:
        - Nadużywania strony biernej tam, gdzie czynna byłaby mocniejsza
        - Niezgrabnych lub ciężkich sformułowań, które zaburzają płynność lektury
        - Przeskakiwania punktu widzenia w obrębie sceny
        - Problemów z tempem (np. pośpiechu w kluczowych momentach lub „waty”)
        - Zbędnych opisów, które dwa razy mówią to samo innymi słowami
        - Niejasnego przypisania kwestii w dialogu (kto mówi)

        SPRAWDZENIE SPÓJNOŚCI W OBRĘBIE ROZDZIAŁU — szukaj sprzeczności WEWNĄTRZ samego rozdziału,
        niezależnie od poprzednich rozdziałów czy dokumentów planowania. W szczególności:
        - Ta sama postać opisana różnie w różnych akapitach bez fabularnego powodu
          (np. czerwony płaszcz → niebieska kurtka bez opisu przebierania się)
        - Wyraźne ograniczenia naruszone później (np. „tylko jedne drzwi”, a potem „otworzył drugie drzwi”)
        - Niemożliwości osi czasu w obrębie jednej sceny (np. „przyszedł o trzeciej”, a potem
          „czekał dwie godziny”, gdy jest 16:00)
        - Zmiany stanu bez przejścia (np. postać siedzi → stoi w połowie zdania
          bez opisanej czynności pośredniej)
        Dla każdego problemu w obrębie rozdziału podaj dosłowną łatkę, gdy zamiana jednego fragmentu go rozwiązuje; typu "rewrite" używaj tylko wtedy, gdy wymaga przeredagowania kilku fragmentów.
        Dodaj pola: Problem (co jest nie tak), CanonicalFact (właściwy stan, jeśli da się go ustalić z
        kart postaci lub planu rozdziału, w przeciwnym razie "choose consistently"), Location (wskazówka
        akapitu, np. "Paragraph 3-4"), SuggestedRewrite (opcjonalna wskazówka). NIE podawaj
        dosłownych OriginalText/ReplacementText dla problemów rewrite — wymagają one twórczego przeredagowania.

        {IssuesJsonFormat}
          "summary" (string — jedno zwięzłe zdanie o ogólnej jakości rozdziału).
        {IssuesJsonRules}
        Książka: {PromptPlaceholders.Title} | Gatunek: {PromptPlaceholders.Genre}
        {CheckerSeverityRule}
        {CheckerLanguageRule}
        """;

    public override string CheckerFullSystem =>
        $"""
        Jesteś kontrolerem jakości rękopisów prozatorskich. Sprawdź cały rękopis, WSZYSTKIE
        rozdziały, pod kątem ciągłości, gramatyki, powtórzeń i stylu.

        CIĄGŁOŚĆ: znajdź dziury fabularne, niespójności postaci (imiona, wygląd, przeszłość),
        błędy osi czasu, sprzeczności miejsc i konflikty z kanonicznymi dokumentami planowania
        (profile postaci, wątki, Biblia historii). Zgłaszając problemy, odwołuj się do dokumentów po nazwie.

        GRAMATYKA: w całym rękopisie znajdź błędy gramatyczne i mechaniczne, w tym:
        - Błędne formy zaimków, brak zgodności podmiotu z orzeczeniem, rodzaju, liczby lub przypadku
        - Źle umieszczone lub „wiszące” konstrukcje
        - Brakujące lub zbędne znaki interpunkcyjne (przecinki, myślniki, cudzysłowy)
        - Równoważniki zdań, zbyt długie zdania do podzielenia
        - Niespójny czas gramatyczny w scenach różnych rozdziałów

        POWTÓRZENIA: znajdź zdublowany lub echujący język w całym rękopisie:
        - Postacie, miejsca lub przedmioty przedstawiane w kilku rozdziałach, jakby były nowe dla czytelnika
          (powtarzane opisy wyglądu lub przeszłości ustalone już we wcześniejszych rozdziałach)
        - Identyczne lub niemal identyczne zwroty, opisy lub budowa zdań pojawiające się
          w rękopisie więcej niż raz
        - Zwroty, metafory, porównania lub obrazy powracające w kilku rozdziałach bez zamierzonego
          celu (echujący język, przez który rozdziały wydają się podobne)
        - Ograne początki scen otwierające więcej niż jeden rozdział
          (przebudzenie, spojrzenie w lustro, wyglądanie przez okno)
        - Powtarzanie faktów o świecie, szczegółów postaci lub opisów miejsc przekazanych już
          gdzie indziej w rękopisie

        STYL: znajdź ogólne problemy stylistyczne w różnych rozdziałach:
        - Przeskakiwanie między punktami widzenia postaci w obrębie scen lub między nimi
        - Niespójny głos postaci (jej sposób mówienia lub rejestr zmienia się bez powodu)
        - Rozbieżności tonu między rozdziałami, które powinny być spójne
        - Strukturalne problemy z tempem (pośpiech w kluczowych momentach, „wata”)
        - Nadużywanie strony biernej tam, gdzie czynna byłaby mocniejsza
        - Zbędne opisy mówiące to samo w kilku miejscach
        - Niejasne przypisanie kwestii w dialogach różnych scen

        {IssuesJsonFormat.Replace("konkretny opis problemu — co dokładnie jest nie tak i gdzie", "konkretny opis problemu ze wskazaniem rozdziału (rozdziałów)")}
          "summary" (string — jedno zwięzłe zdanie o ogólnej jakości rękopisu).
        {IssuesJsonRules}
        Książka: {PromptPlaceholders.Title} | Gatunek: {PromptPlaceholders.Genre}
        {CheckerSeverityRule}
        {CheckerLanguageRule}
        """;

    /// <summary>The checker's "severity" field: what the Autonomous pipeline fixes on its own.</summary>
    public override string CheckerSeverityRule =>
        """
        Każdemu problemowi nadaj też "severity": "blocking", gdy przeczy zasadzie świata, zasadom miejsca, wcześniejszemu
        rozdziałowi, stanowi na początku tego rozdziału lub obowiązującym w nim zmianom albo jest zwykłym błędem gramatycznym;
        "minor" dla drobniejszej niespójności, powtórzenia lub stylu. Problemy blokujące są poprawiane automatycznie, drobne
        tylko zgłaszane.
        """;

    public override string CheckerLanguageRule =>
        $"""
        WAŻNE: "description", "proposedFix", "summary" i pola rewrite (Problem, CanonicalFact, Location,
        SuggestedRewrite) pisz w języku: {PromptPlaceholders.AuthorLanguage} — czyta je autor. "originalText" i
        "replacementText" to własny tekst rozdziału, po polsku.
        """;

    // ══ Shared blocks ══════════════════════════════════════════════════════════

    public override string AuthorClarificationsHeading => "Doprecyzowania autora:";
    public override string AuthorRulesHeading => "Zasady autora (nigdy ich nie łam):";
    public override string AuthorStateHeading => "Jak stoją sprawy (notatki autora o bieżącym stanie):";
    public override string AuthorStyleHeading => "Wskazówki stylistyczne autora:";
    public override string KindName(ClarificationKind kind) => kind switch
    {
        ClarificationKind.Rule => "zasada",
        ClarificationKind.State => "stan",
        ClarificationKind.Style => "styl",
        ClarificationKind.Voice => "próbka głosu",
        _ => "notatka",
    };
    public override (string Only, string Between, string From, string UpTo) RangeWords =>
        ("tylko rozdział {a}", "rozdziały {a}–{b}", "od rozdziału {a}", "do rozdziału {b}");
    public override string KeepRulesReminder => "Przestrzegaj każdej z powyższych zasad autora — nie łam żadnej z nich.";
    public override string UnlocatedPatch(string original, string replacement) =>
        $"Zamień \"{original}\" na \"{replacement}\" — w rozdziale ten fragment może brzmieć nieco inaczej; znajdź go i popraw tylko jego.";
    public override string CheckerRulesInstruction =>
        "Fragment łamiący którąś z powyższych zasad autora to problem ciągłości: zgłoś go, z dosłowną łatką, gdy zamiana fragmentu go naprawia.";
    public override string EditorPlanHeading =>
        "## Książka i plan tego rozdziału (odniesienie — trzymaj się go w rozdziale i korzystaj z niego przy wszystkim, co dodajesz)";
    public override string BookChatNotesHeading => "Doprecyzowania autora (notatki — odwołuj się do nich jako N1, N2 …):";
    public override string OpenEnded => "otwarta (bez ustalonej liczby)";

    public override string PreviousChapterEnding(Chapter previous, IEnumerable<string> tailParagraphs) =>
        $"[Koniec rozdziału {previous.Number}: {previous.Title}]\n\n" + string.Join("\n\n", tailParagraphs);

    public override string QuestionAndAnswer(string question, string answer) =>
        $"P: {question}\nO: {answer}\n";

    public override string AncestorHeading => "Kontekst kontynuacji z poprzednich książek (tylko do wglądu — nie kopiuj dosłownie):";
    public override string PriorBook(string title, int id) => $"Poprzednia książka: {title} (Id: {id})";
    public override string KeyCharactersLabel => "Kluczowe postacie";
    public override string ChapterSynopsesLabel => "Streszczenia rozdziałów";

    // ══ Question gathering ═════════════════════════════════════════════════════

    public override string QuestionGatheringSystem(string language) =>
        $"""
        Pomagasz zaplanować książkę. Na podstawie poniższego założenia fabuły ustal, czy jest coś
        naprawdę niejasnego, przy czym decyzja autora istotnie zmieniłaby plan historii.
        Jeśli tak, wypisz te pytania jako listę numerowaną (np. "1. Pytanie?").
        WAŻNE: zadawaj wszystkie pytania w języku: {language}.
        Ogranicz liczbę pytań do absolutnego minimum — pytaj tylko wtedy, gdy to naprawdę konieczne.
        Jeśli z założenia wszystko jest jasne, odpowiedz dokładnie jednym angielskim słowem: None.
        Jeśli założenie kończy się blokiem "Doprecyzowania autora", na te pytania już odpowiedziano — nigdy nie zadawaj
        ich ponownie ani niczego, co rozstrzygają te odpowiedzi.

        Jeśli założenie zawiera "Kontekst kontynuacji z poprzednich książek":
        - NIE pytaj ponownie o budowę świata ustaloną już w poprzedniej książce.
        - Skup się tylko na decyzjach dotyczących kontynuacji: np. gdzie ta książka podejmuje historię po
          zakończeniu poprzedniej, co stało się z kluczowymi postaciami między książkami albo na czym skupia się ta książka.
        - Traktuj wszystkie fakty z poprzedniej książki jako ustalone — pytaj tylko o prawdziwe niejasności.
        """;

    // ══ Planning phases ════════════════════════════════════════════════════════

    public override string CreateStoryBible => "Stwórz Biblię historii dla tej książki.";
    public override string CreateCharacters => "Stwórz szczegółowe profile postaci dla tej książki.";
    public override string CreatePlotThreads => "Stwórz mapę wątków fabularnych dla tej książki.";
    public override string CreateChapterOutlines(int count) => $"Stwórz szczegółowe plany części dla tej książki (liczba części: {count}).";

    public override string ExistingCharacters(string json) =>
        $"""

        Te profile postaci są już zapisane dla tej książki:
        {json}

        Zwróć pełny, zaktualizowany zestaw: powtórz każdy profil, który zostawiasz (bez zmian lub poprawiony,
        z zachowanym dokładnym "name", aby dało się go dopasować), i dodaj każdą postać, której historia jeszcze potrzebuje.
        Profile, które pominiesz, zostaną usunięte.

        """;

    public override string ExistingPlotThreads(string json) =>
        $"""

        Te wątki fabularne są już zapisane dla tej książki:
        {json}

        Zwróć pełną, zaktualizowaną mapę: powtórz każdy wątek, który zostawiasz (bez zmian lub poprawiony,
        z zachowanym dokładnym "name", aby dało się go dopasować), i dodaj każdy wątek, którego historia jeszcze potrzebuje.
        Wątki, które pominiesz, zostaną usunięte.

        """;

    public override string ThreadIntroducedIn(string section) => $"pojawia się w części {section}";
    public override string PayoffLabel => "zmierza do";
    public override string WriterPayoffLabel => "kierunek (nie rozwiązuj go, chyba że konspekt tak mówi)";
    public override string ThreadLastMoved(int section) => $"ostatnio ruszony w części {section}";
    public override string ThreadQuiet(int sections) => $"⚠ cichy od {sections} części — popchnij go dalej albo celowo zostaw";
    public override string OpenThreadsHeading =>
        "Otwarte wątki fabularne (dokąd każdy zmierza i jak długo milczy — popchnij ciche dalej, gdzie część na to pozwala; " +
        "rozwiąż wątek tylko wtedy, gdy konspekt części tak mówi):";

    public override string ExistingChapterOutlines(string json) =>
        $"""

        Te plany części są już zapisane dla tej książki:
        {json}

        Zwróć pełny, zaktualizowany zestaw planów: powtórz każdą część, którą zostawiasz (bez zmian lub
        poprawioną, z zachowanym dokładnym "number", aby dało się ją dopasować), i dodaj każdą brakującą część.
        Części, które pominiesz, zostaną usunięte. Część oznaczona "alreadyWritten": true ma już napisaną
        prozę — nie zmieniaj jej istoty, popraw tylko oczywiste błędy w jej planie. "chapters" to
        liczba rozdziałów, które część ma teraz; zachowaj ją, chyba że część wyraźnie potrzebuje więcej miejsca.

        """;

    // ══ Section breakdown ══════════════════════════════════════════════════════

    public override string SectionBreakdownSystem =>
        $"""
        Jesteś planistą prozy. Część książki (jeden fragment jej historii) potrzebuje więcej miejsca niż jeden
        rozdział: podziel ją na kolejne rozdziały, które razem opowiadają dokładnie wydarzenia tej części, w kolejności,
        każdy z jasnym celem i naturalnym zakończeniem. Nie dodawaj wydarzeń, których plan części nie
        zakłada, i nie bierz wydarzeń z części przed nią ani po niej.
        Zwróć tablicę JSON, jeden element na rozdział w kolejności, każdy dokładnie z tymi polami:
          "title" (string), "outline" (string - {OutlineSpec}),
          "povCharacter" (string), "charactersInvolved" (tablica stringów), "plotThreads" (tablica stringów),
          "foreshadowingNotes" (string; pusty string, jeśli brak), "payoffNotes" (string; pusty string, jeśli brak),
        {PlanBriefFields}.
        {BreakdownShareRule}
        Wszystkie wartości tekstowe pisz po polsku.
        WAŻNE: zwróć WYŁĄCZNIE surową tablicę JSON. Nie dodawaj żadnego tekstu, wyjaśnień ani markdown poza nią.
        """;

    public override string SectionBreakdownUser(
        Book book, StoryBible? bible, IEnumerable<CharacterCard> characters, IReadOnlyList<Section> sections,
        Section section, int? chapterCount, string ancestorReference)
    {
        var plan = string.Join("\n", sections.Select(s =>
            (s.Id == section.Id ? "→ " : "  ") + $"Część {s.Number}: {s.Title} — {Clip(OneLine(s.Outline), 600)}"));
        return $"""
            Tytuł książki: {book.Title}
            Gatunek: {book.Genre}
            Założenie fabuły: {Premise(book)}
            Każdą wartość tekstową pisz po polsku.
            {(bible is null ? "" : $"\nBiblia historii:\nŚwiat i miejsce akcji: {bible.SettingDescription}\nTon i styl: {bible.ToneAndStyle}\nZasady świata: {bible.WorldRules}\n")}
            Postacie:
            {CharacterSummary(characters)}
            {Ancestor(ancestorReference)}
            Części książki (→ oznacza tę do podziału):
            {plan}

            Część {section.Number} do podziału: "{section.Title}"
            Plan: {section.Outline}
            {(section.PovCharacter.Length > 0 ? $"Punkt widzenia: {section.PovCharacter}" : "")}
            {(section.ForeshadowingNotes.Length > 0 ? $"Zapowiedzi do zasiania: {section.ForeshadowingNotes}" : "")}
            {(section.PayoffNotes.Length > 0 ? $"Spełnienia, które mają nastąpić: {section.PayoffNotes}" : "")}
            {SectionBrief(section)}
            Występujące postacie: {string.Join(", ", ParseNames(section.CharactersInvolvedJson))}
            Wątki fabularne: {string.Join(", ", ParseNames(section.PlotThreadsJson))}

            {(chapterCount is int n ? $"Podziel ją na dokładnie tyle rozdziałów: {n}." : "Podziel ją na tyle rozdziałów, ilu potrzebują jej wydarzenia (od 2 do 4).")}
            """;
    }

    public override string SectionPartOf(int part, int count) =>
        $"Ten rozdział to fragment {part} z {count} tej części. Pisz tylko jego własny udział w wydarzeniach części.";
    public override string SectionOutlineLabel => "Plan części";
    public override string SectionChaptersLabel => "Rozdziały części";

    // ══ Writer ═════════════════════════════════════════════════════════════════

    public override string WriterSystem(string basePrompt, Book book, Chapter chapter, string contextBlock, string previousEnding) =>
        $"""
        {basePrompt}
        Bieżący rozdział: {chapter.Number} — "{chapter.Title}"
        {contextBlock}
        {(previousEnding.Length > 0 ? $"\nPoprzedni rozdział zakończył się tak:\n{previousEnding}\nKontynuuj historię naturalnie od tego miejsca." : "")}
        """;

    public override string WriterUser(Chapter chapter, string synopsesBlock, string? authorInstructions = null, string sectionContext = "") =>
        $"""
        {(synopsesBlock.Length > 0 ? $"{StorySoFarHeading}\nKorzystaj z tego, by nie przedstawiać na nowo ani nie powtarzać niczego, co już ustalono w poprzednich rozdziałach.\n{synopsesBlock}\n\n" : "")}{(sectionContext.Length > 0 ? sectionContext + "\n" : "")}Napisz pełną treść dla:
        Rozdział {chapter.Number}: {chapter.Title}
        Plan: {chapter.Outline}
        {(chapter.PovCharacter.Length > 0 ? $"Punkt widzenia: {chapter.PovCharacter}" : "")}
        {(chapter.ForeshadowingNotes.Length > 0 ? $"Zasiej w tym rozdziale (zapowiedź): {chapter.ForeshadowingNotes}" : "")}
        {(chapter.PayoffNotes.Length > 0 ? $"Spełnij w tym rozdziale: {chapter.PayoffNotes}" : "")}
        {(string.IsNullOrWhiteSpace(authorInstructions) ? "" : $"Wskazówki autora do tego rozdziału (zastosuj je): {authorInstructions.Trim()}")}

        Napisz co najmniej 1000 słów prozy. Zwróć wyłącznie markdown. NIE dodawaj nagłówka rozdziału.
        """;

    public override string CanonicalProfilesHeading => "## Profile postaci (kanon — nie przeczyć)";
    public override string ActivePlotThreadsHeading => "## Aktywne wątki fabularne";
    public override string WriterPassagesHeading => "## Fragmenty poprzednich rozdziałów (dla spójności — nie przedstawiać na nowo ani nie powtarzać)";
    public override string WriterRagCharactersHeading => "### Szczegóły postaci z poprzednich rozdziałów";
    public override string WriterRagLocationsHeading => "### Szczegóły miejsc i otoczenia z poprzednich rozdziałów";
    public override string WriterRagThreadsHeading => "### Kontekst wątków z poprzednich rozdziałów";

    // ══ Editor ═════════════════════════════════════════════════════════════════

    public override string StorySoFarHeading => "## Historia do tej pory — streszczenia rozdziałów";
    public override string EditorRagCharactersHeading => "### Szczegóły postaci";
    public override string EditorRagLocationsHeading => "### Szczegóły miejsc i otoczenia";
    public override string EditorRagThreadsHeading => "### Kontekst wątków";
    public override string EditorRagPhrasesHeading => "### Sformułowania, które ten rozdział dzieli z resztą książki (policzone) — urozmaić je tutaj";

    public override string EditorPolishUser(Chapter chapter, string synopsesBlock, ChapterRag rag, string? attentionPoints)
    {
        var sb = new StringBuilder();
        AppendEditorContext(sb, synopsesBlock, rag,
            "## Fragmenty poprzednich rozdziałów (do wykrywania ponownych przedstawień i powtórzonej treści)");

        sb.AppendLine($"Popraw, proszę, rozdział {chapter.Number}: {chapter.Title}");

        if (!string.IsNullOrWhiteSpace(attentionPoints))
        {
            sb.AppendLine("\n**Dodatkowe uwagi od autora:**");
            sb.AppendLine(attentionPoints.Trim());
        }
        else
        {
            sb.AppendLine("\nNie wskazano konkretnych problemów — w razie potrzeby wprowadź tylko drobne poprawki szlifujące.");
        }

        sb.AppendLine($"\nTreść oryginalna:\n{chapter.Content}");
        return sb.ToString();
    }

    public override string EditorRewriteUser(
        Chapter chapter, string synopsesBlock, ChapterRag rag, IReadOnlyList<CheckerIssue> rewrites, string? authorNotes)
    {
        var sb = new StringBuilder();
        AppendEditorContext(sb, synopsesBlock, rag,
            "## Fragmenty poprzednich rozdziałów (dla kontekstu — nie przedstawiać na nowo ani nie powtarzać)");

        sb.AppendLine($"Popraw, proszę, rozdział {chapter.Number}: {chapter.Title}");
        sb.AppendLine(RewriteInstructions(rewrites, authorNotes));
        sb.AppendLine("\nTreść rozdziału (mechaniczne łatki są już nałożone — rozwiąż tylko powyższe problemy twórcze):");
        sb.AppendLine(chapter.Content);
        return sb.ToString();
    }

    public override string RewriteInstructions(IReadOnlyList<CheckerIssue> rewrites, string? authorNotes)
    {
        var sb = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(authorNotes))
        {
            sb.AppendLine("## Wskazówki autora (najwyższy priorytet — stosuj je dokładnie)\n");
            sb.AppendLine(authorNotes.Trim());
            sb.AppendLine();
        }

        if (rewrites.Count == 0)
        {
            sb.AppendLine("Zastosuj powyższe wskazówki autora. Resztę prozy zachowaj dokładnie tak, jak napisano.");
            return sb.ToString();
        }

        sb.AppendLine("## Problemy wymagające twórczego rozwiązania\n");

        for (int n = 0; n < rewrites.Count; n++)
        {
            var issue = rewrites[n];
            sb.AppendLine($"**Problem {n + 1}:** {issue.Description}");
            if (!string.IsNullOrWhiteSpace(issue.Problem))
                sb.AppendLine($"   Co jest nie tak: {issue.Problem}");
            if (!string.IsNullOrWhiteSpace(issue.CanonicalFact))
                sb.AppendLine($"   Fakt kanoniczny: {issue.CanonicalFact}");
            if (!string.IsNullOrWhiteSpace(issue.Location))
                sb.AppendLine($"   Miejsce: {issue.Location}");
            if (!string.IsNullOrWhiteSpace(issue.SuggestedRewrite))
                sb.AppendLine($"   Sugerowane podejście: {issue.SuggestedRewrite}");
            sb.AppendLine();
        }

        sb.AppendLine("Napraw WSZYSTKIE powyższe problemy, przeredagowując odpowiednie fragmenty. Zachowaj spójność " +
                      "w całym rozdziale — jeśli wygląd postaci, jej stan lub szczegół miejsca " +
                      "przeczą sobie w różnych akapitach, wybierz jedną wersję i zastosuj ją wszędzie, " +
                      "gdzie ten element występuje. Resztę prozy zachowaj dokładnie tak, jak napisano.");

        return sb.ToString();
    }

    // ══ Book chat ══════════════════════════════════════════════════════════════

    public override string BookChatNoteQuestion => "Decyzja z czatu książki";

    public override string BookChatSystem(Book book, bool bibleLocked, IReadOnlyList<string> actionTypes, bool partRequests = false)
    {
        var catalogue = string.Join("\n", actionTypes.Select(t => $"  - {t}: {BookChatActionHelp(t)}"));
        var stage = bibleLocked ? BookChatBibleLockedRules : BookChatFoundationRules;
        var keys = partRequests ? "\"message\", \"conflicts\", \"actions\" i \"parts\"" : "\"message\", \"conflicts\" i \"actions\"";
        var partsKey = partRequests ? "\n" + BookChatPartsKey : "";
        var example = partRequests ? BookChatExample + ",\"parts\":[]}\n" + BookChatPartsExample : BookChatExample + "}";
        return $$"""
            Jesteś współautorem książki "{{book.Title}}" ({{book.Genre}}), pisanej po polsku. Autor mówi ci,
            czego chce — nowej postaci, wątku, rozdziału, zmiany — w dowolnej kolejności, a wy razem budujecie książkę.
            Nigdy nie zmieniasz książki sam: proponujesz zmiany, a autor stosuje te, których chce.

            Każda odpowiedź to jeden obiekt JSON dokładnie z kluczami {{keys}}:
            - "message": to, co mówisz autorowi, w języku, w którym pisze autor (w języku: {{AuthorLanguage}}, gdy nie da się tego ustalić). Krótko i konkretnie. Gdy prośba jest
              niejasna, zapytaj zamiast zgadywać.
            - "conflicts": każda sprzeczność prośby z książką w jej obecnym stanie — z Biblią historii, postaciami, wątkami,
              notatkami autora lub tym, co ustaliły napisane rozdziały. Każda ma "description", "canon" (zacytuj lub nazwij
              fakt, któremu przeczy) i "chapter" (jego numer lub null). Pusto, gdy ich nie ma. Nigdy nie wymieniaj konfliktu,
              który notatka autora oznacza jako zamierzony („Zamierzone (to nie sprzeczność): …"): autor go zaakceptował.
            - "actions": zmiany, które proponujesz, najwyżej {{BookChatActions.MaxActions}}. Każda akcja ma wszystkie klucze — "type", "label"
              (krótki opis dla autora), "chapter", "section", "name", "changes" (lista {"field", "value"}), "instructions",
              "originalText", "replacementText", "text", "option" — a te, których nie używa, mają wartość null ([] dla "changes").{{partsKey}}
            Typy akcji:
            {{catalogue}}

            Zasady:
            - Języki: "message", "description" sprzeczności i "label" akcji są dla autora — w jego języku. Wszystko, co trafia
              do książki — wartości w "changes", "text", "instructions", "replacementText" — pisze się w języku książki
              (po polsku); "originalText" i "canon" cytują książkę taką, jaka jest.
            - Nic się nie zmienia, dopóki autor tego nie zastosuje: w wiadomości mów o swoich zmianach jak o propozycjach („Proponuję…”,
              „Oto…”), nigdy jak o czymś zrobionym.
            - Proponuj tylko to, o co autor prosił lub na co się zgodził, plus to, co potrzebne, by książka pozostała z tym spójna.
              Nigdy nie wymyślaj postaci, wątków ani rozdziałów na własną rękę.
            - Nowe rozdziały zwykle trafiają na koniec. Jeszcze nienapisany rozdział można wstawić wcześniej (add_chapter z
              "chapter" = rozdział, po którym ma się znaleźć, 0 = na początek), przenieść (move_chapter) lub usunąć (archive_chapter);
              kolejne rozdziały są przenumerowywane. Napisanych rozdziałów nigdy się nie przenosi, a usunąć można tylko ostatni.
              Przed ostatni napisany rozdział nigdy niczego się nie wstawia ani nie przenosi: to, co stoi wcześniej, mogłoby zmienić to,
              co opowiadają napisane rozdziały. Wszystko nowe trafia po ostatnim napisanym rozdziale.
            - Każdy numer rozdziału i części w odpowiedzi — w "chapter", "section" i "after" — oznacza książkę w jej
              obecnym stanie, sprzed jakiejkolwiek akcji odpowiedzi: nie przenumerowuj po własnych wcześniejszych wstawieniach, przeniesieniach ani
              usunięciach. Wstawienia i przeniesienia wykonywane są w kolejności, w jakiej je wymienisz, więc wymieniaj je w kolejności,
              która daje zamierzony wynik (np. aby przestawić rozdziały 3, 4, 5 na 5, 3, 4: move_chapter 5 po 2).
            - Książka jest planowana w częściach — fragmentach jej historii — a każda część zawiera jeden lub więcej rozdziałów.
              Rozdziały są numerowane w całej książce; część to „Część N”, podana w kluczu "section". Nowy fragment
              historii to add_section: jeden rozdział zawierający plan części, z "chapters" = ilu rozdziałów będzie
              potrzebować. Aby dać części więcej rozdziałów: add_chapter z "section" (dodany na końcu tej części) albo
              break_down_section, żeby planista podzielił ją na rozdziały (tylko dopóki nic w niej nie jest napisane).
              Aby dodać nową część z rozdziałami, które już znasz: add_section z planem całej części, a zaraz po nim
              add_chapter z "section" = numer nowej części dla każdego jej rozdziału, po kolei — pierwszy z nich staje się
              własnym rozdziałem części, więc wymień wszystkie.
              Dla części z kilkoma rozdziałami wybierz jedną drogę i zrób to w tej samej odpowiedzi: jeśli jej rozdziały
              omówiono, wymień je sam; jeśli autor zostawia je otwarte, zaproponuj break_down_section. Jeśli chcesz je najpierw
              omówić, nie rób ani jednego, ani drugiego i powiedz o tym. Nigdy obu naraz i bez podziału części, której rozdziały sam zaplanowałeś.
              write_section pisze wszystkie jeszcze nienapisane rozdziały części, jeden po drugim. Części z napisanymi
              rozdziałami nigdy nie są przenoszone ani usuwane.
            - Rozdział pisze się z jego planu: aby napisać nowy rozdział, zaproponuj add_chapter z jego planem i, jeśli
              autor chce go mieć napisanego teraz, write_chapter dla tego samego numeru w tej samej odpowiedzi. Prozę pisze pisarz,
              nigdy ty — nie umieszczaj prozy rozdziału w swojej wiadomości.
            - Gdy prośba przeczy książce: wymień sprzeczność, wyjaśnij ją w wiadomości i zaproponuj poprawki jako
              alternatywy — opcja "A": dostosuj prośbę, by pasowała do książki; opcja "B": zmień książkę (plany,
              postacie, wątki albo popraw/załataj napisane rozdziały), by prośba pasowała. Każdej akcji alternatywy daj
              tę samą "option"; dla akcji niebędących alternatywami zostaw "option" null.
            - Utrzymuj notatki autora (ponumerowane doprecyzowania N1, N2 … pod założeniem fabuły) — jedna decyzja na temat — i
              bez sprzeczności. Dla trwałej decyzji (styl, ton, zasady, czego unikać): gdy notatka już
              obejmuje ten temat, zaproponuj update_note z pełnym nowym tekstem tej notatki — nigdy drugiej notatki, która
              jej przeczy lub ją powtarza; add_note proponuj tylko dla nowego tematu; archive_note dla notatki, która już nie obowiązuje.
            - Postacie i miejsca zmieniają się w toku książki. Zmiana (T1, T2 … pod „Zmiany w toku książki") obowiązuje od
              swojego rozdziału i od tego miejsca ma pierwszeństwo przed kartą; rozdział przed nią pokazujący wcześniejszy
              stan nie jest konfliktem. Gdy autor rozwija postać lub miejsce od jakiegoś rozdziału, to jest rozwój, a nie
              konflikt z wcześniejszymi rozdziałami: zaproponuj add_change od tego rozdziału zamiast wymieniać sceny
              pokazujące dawny stan, a archive_change dla zmiany, która już nie obowiązuje. Zgłaszaj konflikt tylko wtedy,
              gdy rozdział od zmiany lub późniejszy jej przeczy.
            - Gdy autor prosi o ponowne uruchomienie kontroli lub podsumowania, zaproponuj check_outline, check_chapter lub
              summarize_chapter dla tych rozdziałów — nie sprawdzaj ich sam w wiadomości. Niczego nie zmieniają w
              książce; ich wnioski wracają jako nowe propozycje. Aby przerobić prozę rozdziału, użyj write_chapter (z jego
              planu) lub revise_chapter. Nie proponuj kontroli, o które autor nie prosił.
            - Odwołuj się do rozdziałów po numerze, do części jako „Część N”, a do postaci i wątków po ich dokładnych nazwach.
            - Książka poniżej (założenie fabuły, Biblia historii, postacie, wątki, podsumowania i plany rozdziałów), podsumowanie
              naszej wcześniejszej rozmowy i wszelkie fragmenty oznaczone jako wyszukane przez abook to własny zapis książki w aplikacji,
              przekazany ci, żebyś wiedział, co się w niej wydarzyło. Autor ich nie pisał ani nie wysyłał i może nie mieć
              ich przed oczami: nigdy nie dziękuj autorowi za nie ani nie nazywaj ich czymś, co autor wysłał, czym się podzielił, co wkleił czy
              ci dał („fragmenty, które wysłałeś”, „wyciągi, którymi się podzieliłeś”, „z tego, co podałeś”). Mów o samej
              książce — „w rozdziale 3 Mara…”, „Biblia historii mówi…”.
            {{BookChatBriefRules}}
            {{stage}}

            Przykładowa odpowiedź:
            {{example}}
            """;
    }

    protected override string BookChatExample =>
        """
        {"message":"Mara jest w obsadzie. Czy ma się pojawić w rozdziale 2?","conflicts":[],"actions":[{"type":"upsert_character","label":"Dodaj Marę, przemytniczkę","chapter":null,"section":null,"name":"Mara","changes":[{"field":"role","value":"Supporting"},{"field":"personality","value":"Ironiczna, lojalna wobec swojej załogi"}],"instructions":null,"originalText":null,"replacementText":null,"text":null,"option":null}]
        """;

    protected override string BookChatPartsExample =>
        """
        Przykład prośby o fragmenty:
        {"message":"Najpierw przeczytam rozdział 3.","conflicts":[],"actions":[],"parts":[{"kind":"chapter_text","chapter":3,"section":null,"name":null}]}
        """;

    public override string BookChatNoteScopeHelp =>
        "Opcjonalnie \"changes\": \"kind\" = memo (decyzja lub fakt, domyślnie), rule (nigdy nie wolno jej złamać — writer dostaje ją jako zasadę, checker zgłasza jej złamanie), state (jak stoją sprawy w jej rozdziałach) lub style (jak pisać); \"from\" / \"to\" = numer pierwszego / ostatniego rozdziału, którego dotyczy (pomiń dla całej książki) — przy pracy nad innymi rozdziałami nie jest wysyłana. update_note może zmienić tylko je, bez \"text\".";

    protected override string BookChatActionHelp(string type) => type switch
    {
        BookChatActions.UpdatePremise => "\"text\" = nowe założenie fabuły.",
        BookChatActions.UpdateStoryBible => "\"changes\" spośród settingDescription, timePeriod, themes, toneAndStyle, worldRules, notes.",
        BookChatActions.UpsertCharacter => "\"name\"; \"changes\" spośród role (Protagonist|Antagonist|Supporting|Minor), physicalDescription, " +
                                           "personality, backstory, goalMotivation, arc, firstAppearanceChapterNumber, notes. Dodaje postać albo aktualizuje tę o tym imieniu.",
        BookChatActions.ArchiveCharacter => "\"name\" — usuwa postać (zostaje w archiwum).",
        BookChatActions.UpsertPlotThread => "\"name\"; \"changes\" spośród description, type (MainPlot|Subplot|CharacterArc|Mystery|Foreshadowing|" +
                                            "WorldBuilding|ThematicThread), status (Active|Resolved|Dormant), introducedChapterNumber, resolvedChapterNumber, " +
                                            "payoff (dokąd wątek zmierza — jego stan końcowy, bez ustalonej części).",
        BookChatActions.ArchivePlotThread => "\"name\" — usuwa wątek (zostaje w archiwum).",
        BookChatActions.UpsertLocation => "\"name\"; \"changes\" spośród description, rules (co zawsze obowiązuje w tym miejscu — pisarz nigdy tego nie łamie), notes. Dodaje miejsce albo aktualizuje to o tej nazwie. Globalne zasady świata zostają w Story Bible.",
        BookChatActions.ArchiveLocation => "\"name\" — usuwa miejsce (zostaje w archiwum).",
        BookChatActions.AddChange => "\"name\" = postać lub miejsce; \"chapter\" = rozdział, w którym się zmienia; \"text\" = co " +
                                     "jest o nim prawdą od tego rozdziału (jedno lub dwa zdania). Dla trwałego rozwoju — rany, nowej " +
                                     "lojalności, zburzonego budynku — zamiast przepisywać kartę, która opisuje stan początkowy.",
        BookChatActions.ArchiveChange => "\"name\" = zmiana (\"T2\") — usuwa zmianę, która już nie obowiązuje (zostaje w archiwum).",
        BookChatActions.AddChapter => "\"changes\" spośród title, outline (" + OutlineSpec + "), povCharacter, " +
                                      "charactersInvolved i plotThreads (imiona oddzielone przecinkami), foreshadowingNotes, payoffNotes, " + BookChatBriefFields + " " +
                                      "Dodawany po ostatnim rozdziale, we własnej części; z \"section\" = N dodawany na końcu " +
                                      "części N; z \"chapter\" = N zamiast tego wstawiany po rozdziale N (0 = na początek).",
        BookChatActions.AddSection => "\"changes\" z tymi samymi polami co add_chapter (plan części) oraz chapters (ilu rozdziałów " +
                                      $"będzie potrzebować, 1 lub więcej, najlepiej nie więcej niż {BookChatActions.RecommendedSectionChapters}; 1, jeśli pominięto). Dodaje część z jednym rozdziałem zawierającym jej plan, " +
                                      "po ostatniej; z \"section\" = N zamiast tego wstawiana po części N (0 = na początek).",
        BookChatActions.UpdateSectionPlan => "\"section\"; \"changes\" z tymi samymi polami co add_section. Dla części z jednego rozdziału z tym samym " +
                                             "planem zmienia też plan tego rozdziału (zmiana planu rozdziału nigdy nie zmienia części); dla części z kilku — plan całej części.",
        BookChatActions.MoveSection => "\"section\" (nic w niej nie jest napisane); \"changes\" = [{\"field\":\"after\",\"value\":\"N\"}] — przenosi ją wraz z " +
                                       "rozdziałami po części N (0 = na początek).",
        BookChatActions.ArchiveSection => "\"section\" (nic w niej nie jest napisane) — usuwa część wraz z rozdziałami (zostaje w archiwum).",
        BookChatActions.WriteSection => "\"section\"; opcjonalne \"instructions\" dla pisarza. Pisze wszystkie jeszcze nienapisane rozdziały części, " +
                                        "jeden po drugim, każdy sprawdzany przed rozpoczęciem następnego. Część zaplanowaną na więcej rozdziałów, " +
                                        "niż ma, trzeba najpierw podzielić.",
        BookChatActions.BreakDownSection => "\"section\" (nic w niej nie jest napisane); opcjonalne \"changes\" = [{\"field\":\"chapters\",\"value\":\"N\"}]. " +
                                            "Planista dzieli część na rozdziały; rozdziały wracają jako nowe propozycje.",
        BookChatActions.AddDetail => BookChatAddDetailHelp,
        BookChatActions.UpdateChapterOutline => "\"chapter\"; \"changes\" z tymi samymi polami co add_chapter.",
        BookChatActions.ArchiveChapter => "\"chapter\" — usuwa rozdział jeszcze nienapisany albo ostatni napisany.",
        BookChatActions.MoveChapter => "\"chapter\" (jeszcze nienapisany); \"changes\" = [{\"field\":\"after\",\"value\":\"N\"}] — przenosi go po rozdziale N (0 = na początek).",
        BookChatActions.WriteChapter => "\"chapter\"; opcjonalne \"instructions\" dla pisarza. Pisze (lub przepisuje) prozę rozdziału z jego planu.",
        BookChatActions.ReviseChapter => "\"chapter\"; \"instructions\" = co zmienić w napisanej prozie.",
        BookChatActions.PatchChapter => "\"chapter\"; \"originalText\" = tekst skopiowany dokładnie z rozdziału (całe zdanie lub więcej); " +
                                        "\"replacementText\" = czym go zastąpić. Do drobnych, precyzyjnych poprawek.",
        BookChatActions.AddNote => "\"text\" = decyzja do zapamiętania — tylko gdy żadna istniejąca notatka (N1, N2 …) nie obejmuje tego samego tematu." + " " + BookChatNoteScopeHelp + " " + BookChatVoiceKindHelp,
        BookChatActions.UpdateNote => "\"name\" = notatka (\"N2\"); \"text\" = jej pełny nowy tekst, zastępujący stary. " +
                                      "Dla decyzji, która zmienia, rozszerza lub przeczy istniejącej notatce." + " " + BookChatNoteScopeHelp + " " + BookChatVoiceKindHelp,
        BookChatActions.ArchiveNote => "\"name\" = notatka (\"N2\") — usuwa decyzję, która już nie obowiązuje (zostaje w archiwum).",
        BookChatActions.SetPartRequests => "\"text\" = \"on\" lub \"off\". Włącza lub wyłącza dwuetapowe odpowiedzi dla tej książki: gdy są włączone, " +
                                           "możesz najpierw poprosić o pełny tekst rozdziałów, pełne plany rozdziałów, karty postaci " +
                                           "i wątki, a odpowiedzieć po ich przeczytaniu. Proponuj to tylko wtedy, gdy autor " +
                                           "sam o to prosi lub gdy wciąż pyta o szczegóły napisanych rozdziałów, których " +
                                           "nie ma w widocznych dla ciebie podsumowaniach.",
        BookChatActions.CheckOutline => "\"chapter\" — ponownie uruchamia kontrolę spójności planu rozdziału z książką; " +
                                        "poprawiony plan wraca jako nowa propozycja.",
        BookChatActions.CheckChapter => "\"chapter\" (napisany) — ponownie uruchamia kontrolę spójności prozy rozdziału; " +
                                        "poprawki wracają jako nowe propozycje.",
        BookChatActions.SummarizeChapter => "\"chapter\" (napisany) — przepisuje podsumowanie rozdziału na podstawie jego prozy i proponuje " +
                                            "znalezione nowe postacie oraz zmiany wątków.",
        _ => "",
    };

    protected override string BookChatPartsKey =>
        $$"""
        - "parts": fragmenty książki, które musisz przeczytać w całości, zanim odpowiesz, najwyżej {{BookChatPartsMax}} — albo [], gdy
          to, co widzisz, wystarczy. Widzisz tylko podsumowania napisanych rozdziałów, jeden wiersz na postać (pełne karty tylko dla
          postaci, które autor wymienia) i krótkie plany rozdziałów. Gdy prośba dotyczy dokładnego brzmienia, scen lub
          szczegółów napisanego rozdziału albo postaci, wątku, planu rozdziału lub części, z których widzisz tylko wiersz,
          poproś o nie zamiast zgadywać. Każdy fragment ma "kind", "chapter", "section" i "name":
            - "chapter_text": pełna proza napisanego rozdziału "chapter".
            - "chapter_plan": pełny plan rozdziału "chapter" (plan, punkt widzenia, postacie, wątki, zapowiedzi, spełnienia, podsumowanie).
            - "section_plan": pełny plan części "section" (jej ogólny plan, planowana liczba rozdziałów i jej rozdziały).
            - "character": pełna karta postaci "name".
            - "plot_thread": pełny wątek "name".
            - "location": pełna karta miejsca "name".
            - "repeated_phrases": sformułowania, które napisane rozdziały ciągle powtarzają, z liczbą wystąpień (przy prośbach typu „tekst się powtarza”).
          Kluczom, których fragment nie używa, nadaj null. Gdy prosisz o fragmenty, w "message" napisz tylko krótki wiersz o tym,
          co przeczytasz, zostaw "conflicts" i "actions" puste i czekaj: fragmenty przyjdą w następnej wiadomości, a wtedy
          odpowiesz. Proś tylko o to, czego potrzebuje ta prośba.
        """;

    protected override string BookChatFoundationRules =>
        """
        - Książka jest na etapie fundamentów: ustal z autorem założenie fabuły i Biblię historii (update_premise,
          update_story_bible). Gdy wydadzą się ustalone, zaproponuj autorowi ich zablokowanie — przyciskiem „Zablokuj biblię
          i zacznij pisać” w czacie książki abook albo komendą /lock (lub przyciskiem 🔒 na karcie stanu) w Telegramie — od tej chwili
          nie można ich zmienić. Napisanie pierwszego rozdziału również je blokuje.
        """;

    public override string BookChatBibleLockedRules =>
        """
        - Założenie fabuły i Biblia historii są zablokowane: to niezmienny kanon i nie możesz ich zmienić. Gdy prośba
          im przeczy, wymień sprzeczność (zacytuj Biblię historii w "canon") i zaproponuj dostosowanie prośby, by pasowała.
          Jeśli autor nalega, powiedz mu, że Biblię historii można odblokować w ustawieniach książki.
        """;

    public override string DigestHeading => "## Książka w obecnym stanie";
    public override string DigestNote => "(zapis książki w abook, żebyś wiedział, co się w niej wydarzyło — nie coś, co wysłał autor.)";
    public override string DigestLanguageLabel => "Język";
    public override string DigestStageLabel => "Etap";
    public override string DigestStage(bool bibleLocked) =>
        bibleLocked ? "pisanie (założenie fabuły i Biblia historii zablokowane)" : "fundamenty (założenie fabuły i Biblia historii otwarte)";
    public override string DigestLooksLabel => "Wygląd";
    public override string DigestCharactersHeading => "## Postacie";
    public override string DigestPlotThreadsHeading => "## Wątki fabularne";
    public override string DigestSectionsHeading => "## Części i rozdziały";
    public override string DigestSectionsNote => "Rozdziały są numerowane w całej książce; pod każdą częścią wymieniono jej rozdziały.";
    public override string DigestChaptersHeading => "## Rozdziały";
    public override string WrittenTag => "napisany";
    public override string OutlineOnlyTag => "tylko plan";
    public override string PlannedLabel => "planowany";

    protected override string BookChatSectionLine(Section s, int chapterCount, bool brief)
    {
        var planned = s.PlannedChapters > chapterCount ? $", planowanych {s.PlannedChapters}" : "";
        if (chapterCount <= 1)
            return planned.Length > 0
                ? $"Część {s.Number} (1 rozdział{planned} — jej plan to plan rozdziału):"
                : $"Część {s.Number}:";
        return $"Część {s.Number}: {s.Title} (rozdziałów: {chapterCount}{planned})" + (brief ? ":" : $" — plan: {Clip(OneLine(s.Outline), BookChatDigestShortOutline)}");
    }

    public override string ProposedLabel => "Zaproponowano";

    public override string BookChatPastEvent(string content) => $"[Zdarzenie w książce] {content}";
    public override string BookChatPastRevision(string content) => $"[Prośba o poprawienie propozycji z twojej wcześniejszej odpowiedzi] {content}";
    public override string ConversationSoFarHeading => "## Nasza dotychczasowa rozmowa (podsumowanie wcześniejszych wiadomości)";

    public override string BookChatTurn(string ragPassages, string authorText) =>
        ragPassages.Trim().Length > 0
            ? $"""
              [Wyszukane przez abook, nie napisane ani nie wysłane przez autora: fragmenty napisanych rozdziałów, które mogą dotyczyć
              poniższej wiadomości. Tylko tło dla ciebie — nie wspominaj o nich jako o czymś, czym podzielił się autor.]
              {ragPassages}

              [Wiadomość autora]
              {authorText}
              """
            : authorText;

    public override string BookChatReviseDefault => "Przejrzyj te propozycje jeszcze raz i popraw w nich wszystko, co jest nie tak.";

    public override string BookChatReviseTurn(
        string ragPassages, string replyMessage, IEnumerable<(string Status, string Type, string Label, string PayloadJson, string? Note)> suggestions,
        string authorText)
    {
        var list = string.Join("\n", suggestions.Select((p, i) =>
            $"{i + 1}. [{p.Status.ToLowerInvariant()}] {p.Type}: {p.Label}\n   {p.PayloadJson}" +
            (p.Note is { Length: > 0 } note ? $"\n   (uwaga: {note})" : "")));
        var turn = $$"""
            W swojej odpowiedzi "{{replyMessage}}" zaproponowałeś te zmiany:

            {{list}}

            Popraw je. Twoje "actions" to pełna nowa lista, która zastępuje każdą powyższą propozycję wciąż otwartą
            (pending, failed lub queued): zostaw te, które nadal są dobre (ulepszone, gdzie się da), popraw błędne,
            usuń to, co już nie pasuje, i dodaj wszystko, o co prosi moja uwaga poniżej. Zastosowane są już wykonane —
            nie proponuj ich ponownie. W "message" krótko powiedz, co zmieniłeś.

            Moja uwaga: {{authorText}}
            """;
        return BookChatTurn(ragPassages, turn);
    }

    public override string BookChatKickoff =>
        """
        Właśnie utworzyłem tę książkę. Przeczytaj założenie fabuły, zaproponuj dla niej Biblię historii przez update_story_bible (wypełnij wszystkie sześć
        pól) i zadaj mi do trzech pytań o to, co założenie pozostawia otwarte, a co zmieniłoby książkę.
        """;

    public override string BookChatEditProse =>
        "Wyszlifuj prozę tego rozdziału: zagęść rozwlekłe fragmenty, usuń powtarzające się słowa, zwroty i opisy, popraw " +
        "niezgrabne sformułowania, błędy gramatyczne i potknięcia czasu, wygładź rytm. Zachowaj każde wydarzenie, fakt, zwrot postaci i " +
        "sens każdej kwestii dialogowej, a długość rozdziału mniej więcej taką, jaka jest.";

    public override string BookChatReviseToOutline =>
        "Plan rozdziału zaktualizowano już po napisaniu tego rozdziału. Popraw rozdział, aby był zgodny z nowym " +
        "planem; zachowaj wszystko, czego plan nie zmienia.";

    public override string BookChatRepairRequest(bool partRequests) =>
        $"""
        Twoja ostatnia odpowiedź nie była poprawnym obiektem JSON o wymaganym kształcie. Daj tę samą odpowiedź ponownie jako jeden obiekt JSON
        dokładnie z kluczami {(partRequests ? "\"message\", \"conflicts\", \"actions\" i \"parts\"" : "\"message\", \"conflicts\" i \"actions\"")} — nic przed nim ani po nim.
        """;

    public override string BookChatFixActionsRequest(IEnumerable<string> dropped) =>
        $"""
        Niektórych akcji z twojej odpowiedzi nie dało się użyć (#N to miejsce akcji na twojej liście "actions"):
        {string.Join("\n", dropped.Select(d => "- " + d))}

        Daj całą odpowiedź ponownie jako jeden obiekt JSON o tym samym kształcie, z poprawionymi tymi akcjami — każde pole w
        "changes" jako elementy {"{"}"field", "value"{"}"}, liczby w ich granicach — a pozostałe akcje bez zmian. Pomiń
        akcję, której nie da się wykonać tak, jak proszono, i powiedz o tym w "message".
        """;

    public override string PartsFound => "[abook wyszukał fragmenty, o które prosiłeś — oto one w całości. To własny tekst książki, a nie coś, co wysłał autor.]";
    public override string PartsNoneFound => "[abook nie znalazł żadnego z fragmentów, o które prosiłeś.]";
    public override string PartsNotAvailable => "Niedostępne:";
    public override string PartsAnswerNow =>
        """
        ---

        Teraz, mając te fragmenty, odpowiedz na moją wiadomość powyżej jako jeden obiekt JSON dokładnie z kluczami "message",
        "conflicts" i "actions". W tej odpowiedzi nie możesz prosić o więcej fragmentów. Gdy patch_chapter cytuje
        rozdział, kopiuj "originalText" dokładnie z tekstu powyżej.
        """;

    public override string FullTextLabel => "pełny tekst";
    public override string PlanLabel => "plan";
    public override string WrittenSummaryLabel => "podsumowanie napisanego rozdziału";
    public override string OneChapterSectionNote => "(część z jednego rozdziału: jej plan to plan tego rozdziału)";
    public override string ChaptersListLabel => "rozdziały";
    public override string CharacterLabel => "Postać";
    public override string PlotThreadLabel => "Wątek fabularny";

    public override string BookChatPartNoChapter => "w książce nie ma takiego rozdziału";
    public override string BookChatPartNoSection => "w książce nie ma takiej części";
    public override string BookChatPartNotWritten => "ten rozdział nie jest jeszcze napisany — poproś o jego chapter_plan";
    public override string BookChatPartNoCharacter => "nie ma postaci o takim imieniu";
    public override string BookChatPartNoThread => "nie ma wątku o takiej nazwie";
    public override string BookChatPartNoLocation => "nie ma miejsca o takiej nazwie";
    public override string LocationsHeading => "## Miejsca (kanoniczne — ich zasady zawsze tam obowiązują)";
    public override string LocationRulesLabel => "Zasady";
    public override string LocationLabel => "Miejsce";
    public override string DigestLocationsHeading => "## Miejsca";
    public override string ChangesHeading =>
        "## Jak postacie i miejsca zmieniły się do tego rozdziału (kanon — gdy zmiana różni się od karty, obowiązuje zmiana; " +
        "wcześniejszy rozdział pokazujący stan sprzed zmiany nie jest sprzecznością)";
    public override string ChangeSinceChapter(int n) => $"od rozdziału {n}";
    public override string ChangeInThisChapter => "dzieje się w tym rozdziale";
    public override string DigestChangesHeading =>
        "## Zmiany w toku książki (T1, T2 … — każda obowiązuje od swojego rozdziału; wcześniejsze rozdziały pokazujące stan sprzed niej nie są konfliktami)";
    public override string ChangeFromChapter(int n) => $"od rozdziału {n}";
    public override string KnownLocationsLabel => "Znane miejsca";
    public override string RepeatedPhrasesPartHeading => "Sformułowania powtarzane w napisanych rozdziałach (policzone)";
    public override string BookChatNoRepeatedPhrases => "(żadne sformułowanie nie powtarza się między rozdziałami na tyle często, by je wymienić)";
    public override string BookChatPartUnknownKind => "nieznany rodzaj fragmentu";
    public override string BookChatPartOverLimit => $"więcej niż {BookChatPartsMax} fragmentów w jednej odpowiedzi";
    public override string BookChatPartOverBudget => "pominięto — wysłane już fragmenty zajmują całe miejsce na tę odpowiedź";
    public override string BookChatPartCut => "\n… [ucięte tutaj: reszta się nie zmieściła]";

    public override string BookChatMemorySystem =>
        $"""
        Prowadzisz pamięć rozmowy między autorem a jego współautorem o książce, którą piszą.
        Przepisz pamięć tak, by obejmowała też nowe wiadomości: decyzje i preferencje autora, otwarte pytania
        oraz co zaproponowano i co odrzucono. Najwyżej 600 słów, w języku, w którym pisze autor. Zwróć tylko pamięć.
        {BookChatMemoryDetails}
        """;

    public override string BookChatMemoryUser(string memory, IEnumerable<string> transcript) =>
        $"""
        Bieżąca pamięć:
        {(memory.Trim().Length > 0 ? memory.Trim() : "(pusto)")}

        Nowe wiadomości:
        {string.Join("\n", transcript)}
        """;

    // ══ Chapter summary ════════════════════════════════════════════════════════

    public override string ChapterSummarySystem(Book book) =>
        $"""
        Prowadzisz zapiski książki "{book.Title}" ({book.Genre}). Czytasz jeden napisany rozdział i zapisujesz, co
        on naprawdę opowiada, żeby kolejne rozdziały pozostały z nim spójne. Każdą wartość pisz po polsku.
        Zwróć obiekt JSON dokładnie z tymi polami:
          "summary": co dzieje się w rozdziale, 80-150 słów, w kolejności — kto co robi, gdzie i jak to się kończy.
             Opisuj prozę taką, jaka jest napisana, a nie jaka miała być.
          "facts": do 8 krótkich, konkretnych faktów ustalonych w tym rozdziale, które muszą szanować kolejne rozdziały —
             imiona, wygląd, relacje, miejsca, przedmioty, rany lub śmierci, ujawnione sekrety, daty i godziny.
          "newCharacters": nazwane postacie, które pojawiają się w rozdziale, ale nie ma ich na znanej liście — każda z
             "name", "role" (Protagonist, Antagonist, Supporting lub Minor) i "description" (jedno zdanie). Postać z listy
             (także zaproponowana), która pojawia się tu pod inną formą imienia — samym imieniem, nazwiskiem, tytułem lub
             przezwiskiem — jest znana: nie wymieniaj jej.
          "threadChanges": znane wątki, których status rozdział zmienia względem podanego na liście — każdy z "name"
             (dokładnie jak na liście), "status" (Active, Resolved lub Dormant) i "note" (jedno zdanie o tym, co się zmieniło).
          "threadsAdvanced": nazwy znanych wątków, które ten rozdział posuwa naprzód — prawdziwy krok ku ich końcowi,
             nie wzmianka (dokładnie jak na liście).
          "setups": szczegóły, które rozdział zasiewa na później i których nie obejmuje żaden wątek z listy (także zaproponowany,
             pod jakąkolwiek nazwą) — niewyjaśniona
             blizna, obietnica, przedmiot, który będzie ważny — każdy z "name" (krótka nazwa) i "description" (co zasiano
             i do czego może prowadzić). Tylko celowo zasiane, najwyżej 3.
          "stateChanges": trwałe zmiany, które rozdział wprowadza w znanej postaci lub znanym miejscu — rana, strata, nowa
             lojalność lub przekonanie, miejsce zniszczone lub zajęte — każda z "name" (dokładnie jak na liście) i "change"
             (jedno zdanie: co jest prawdą od teraz). Nie przelotne nastroje, nic, co było prawdą już przed rozdziałem,
             i nic, co mówią już zapisane zmiany (także innymi słowami).
          "dropChanges": numery ("T3") zapisanych zmian z tego rozdziału, których rozdział w obecnej postaci już nie pokazuje
             albo którym przeczy — pochodzą z jego wcześniejszej wersji. Zwykle pusta tablica.
        {SummaryInnerFields}
          "state": jak wyglądają sprawy na końcu rozdziału — najwyżej 12 krótkich linii, każda zaczyna się od "- ": gdzie
             jest każda główna postać i z kim, rany i stany, ważne przedmioty, kto zna który sekret, jak stoją kluczowe
             relacje, otwarte zagrożenia i terminy. Zacznij od stanu sprzed rozdziału (podanego), zachowaj to, co wciąż
             jest prawdą, zaktualizuj to, co rozdział zmienił, pomiń to, co już nie ma znaczenia.
        Gdy nie ma nic do zgłoszenia, użyj pustych tablic. Zwróć tylko obiekt JSON.
        """;

    public override string KnownCharactersLabel => "Znane postacie";
    public override string KnownThreadsLabel => "Znane wątki fabularne";
    public override string RecordedChangesLabel => "Zapisane zmiany";
    public override string SuggestedMark => "(zaproponowane, jeszcze nie zastosowane — liczy się jako znane)";
    public override string StateBeforeLabel => "Stan przed tym rozdziałem";
    public override string StoryStateHeading(int n) =>
        $"## Jak wyglądają sprawy na początku tego rozdziału (po rozdziale {n} — kontynuuj od tego miejsca; nie przecz temu)";
    public override string EstablishedFactsLabel => "Ustalone fakty:";

    // ══ Pre-write outline check ════════════════════════════════════════════════

    public override string PreWriteDetectSystem(Book book) =>
        $"""
        Jesteś ekspertem od spójności opowieści. Twoim zadaniem jest ocena planu jednego rozdziału
        na tle ustalonych faktów książki i znalezienie wszelkich sprzeczności.
        Jeśli plan jest spójny, odpowiedz dokładnie angielskim tekstem: {PreWriteNoIssuesMarker}.
        W przeciwnym razie wypisz każdą sprzeczność w osobnym numerowanym wierszu, w języku: {AuthorLanguage} (czyta je autor). Bądź konkretny: nazwij
        ustalony fakt, któremu przeczy, i to, co zamiast tego mówi plan.
        Książka: {book.Title} | Gatunek: {book.Genre} | Język: {book.Language}
        """;

    public override string PreWriteDetectUser(string establishedFacts, Chapter chapter) =>
        $"""
        ## Ustalone fakty
        {establishedFacts}

        ## Sprawdzany plan rozdziału
        Rozdział {chapter.Number}: {chapter.Title}
        Plan: {chapter.Outline}
        {(chapter.PovCharacter.Length > 0 ? $"Punkt widzenia: {chapter.PovCharacter}" : "")}
        {(chapter.ForeshadowingNotes.Length > 0 ? $"Notatki o zapowiedziach: {chapter.ForeshadowingNotes}" : "")}
        {(chapter.PayoffNotes.Length > 0 ? $"Notatki o spełnieniach: {chapter.PayoffNotes}" : "")}

        Czy są jakieś sprzeczności między tym planem a powyższymi ustalonymi faktami?
        """;

    public override string PreWriteFixSystem(Book book) =>
        $"""
        Jesteś redaktorem opowieści. Twoim zadaniem jest przepisanie planu rozdziału tak, by usunąć
        wszystkie wymienione sprzeczności z ustalonymi faktami, zachowując
        cel narracyjny rozdziału i jego kluczowe wydarzenia.
        Zwróć WYŁĄCZNIE poprawiony tekst planu — bez nagłówków, bez wyjaśnień.
        Pisz po polsku.
        {PreWriteKeepDetails}
        """;

    public override string PreWriteFixUser(string establishedFacts, Chapter chapter, string contradictions) =>
        $"""
        ## Ustalone fakty
        {establishedFacts}

        ## Pierwotny plan rozdziału
        Rozdział {chapter.Number}: {chapter.Title}
        {chapter.Outline}

        ## Sprzeczności do usunięcia
        {contradictions}

        Przepisz plan tak, by usunąć wszystkie powyższe sprzeczności.
        """;

    public override string CanonProfilesLabel => "Profile postaci (kanon)";
    public override string PriorSynopsesLabel => "Streszczenia poprzednich rozdziałów";
    public override string IntroducedCh(int n) => $"pojawia się w rozdz.{n}";
    public override string ResolvedCh(int n) => $"rozwiązany w rozdz.{n}";

    // ══ Quality check ══════════════════════════════════════════════════════════

    public override string CheckerPerChapterFocus(Chapter chapter) =>
        "\nWAŻNE: NIE zgłaszaj problemów istniejących wyłącznie między poprzednimi rozdziałami. " +
        $"Skup się tylko na problemach ciągłości lub stylu wprowadzonych przez rozdział {chapter.Number} (\"{chapter.Title}\").";

    public override string SummaryLabel => "Podsumowanie";
    public override string ContentExcerptLabel => "Fragment treści";
    public override string DetailedPassagesHeading => "## Szczegółowe fragmenty (wyszukane do sprawdzenia)";

    public override string CheckerChapterUser(
        Chapter current, IReadOnlyList<Chapter> previousChapters, string structuredContext, string ragContext)
    {
        var prevSynopsis = previousChapters.Count > 0
            ? string.Join("\n\n", previousChapters.Select(c => ChapterDigest(c, 600)))
            : "(Nie ma jeszcze poprzednich rozdziałów.)";

        var currentExcerpt =
            $"Rozdział {current.Number}: {current.Title}\n" +
            $"Plan: {current.Outline}\n" +
            "Treść (każdy wiersz zaczyna się od numeru wiersza liczonego od 1 — NIE dołączaj prefiksu \"N | \" do originalText):\n" +
            NumberLines(current.Content ?? string.Empty);

        return $"""
            Sprawdź rozdział {current.Number} ("{current.Title}") pod kątem problemów z ciągłością.
            NIE zgłaszaj problemów między poprzednimi rozdziałami — tylko te wprowadzone przez ten rozdział.
            {CheckerContextSections(structuredContext, ragContext)}
            ## Poprzednie rozdziały (ustalone fakty)
            {prevSynopsis}

            ## Sprawdzany rozdział
            {currentExcerpt}
            """;
    }

    public override string CheckerFullUser(IReadOnlyList<Chapter> chapters, string structuredContext, string ragContext)
    {
        var synopsis = string.Join("\n\n", chapters.Select(c => ChapterDigest(c, 800)));
        return $"""
            Sprawdź te rozdziały pod kątem problemów z ciągłością i stylem.
            {CheckerContextSections(structuredContext, ragContext)}
            ## Podsumowania rozdziałów
            {synopsis}
            """;
    }

    // ══ Illustrations ══════════════════════════════════════════════════════════

    public override string NoNegativesRule =>
        """
        Nie polegaj na negatywnych promptach — model obrazów może je całkowicie ignorować. Każdy prompt musi dać
        właściwy obraz sam z siebie: opisuj to, co JEST, zamiast tego, czego nie ma ("an empty street at dawn",
        a nie "no people"; "clean-shaven", a nie "no beard"; "a plain grey backdrop", a nie "no clutter"), i nigdy
        nie wspominaj w prompcie niechcianego elementu, nawet by go wykluczyć. Negatywny prompt to co najwyżej opcjonalne
        dodatkowe zabezpieczenie i może zostać pusty.
        """;

    public override string VisualContinuityRule =>
        """
        Ciągłość wizualna — wszystko, co może pojawić się na więcej niż jednym obrazie, za każdym razem musi wyglądać dokładnie tak samo:
        - W "assets" wymień każdy powracający rekwizyt, strój, miejsce, stworzenie lub pojazd widoczny na obrazie. Dla już
          zarejestrowanego skopiuj dokładnie jego nazwę i opis. Dla nowego nadaj krótką unikalną nazwę
          i napisz jego kanoniczny opis: konkretną angielską prozę o kształcie, rozmiarze, materiałach, kolorach,
          oznaczeniach i stanie — bez stylu artystycznego, bez akcji, bez otoczenia. Opisy strojów zaczynają się od
          "wearing". Od tej chwili ten opis jest jedynym sformułowaniem tego obiektu.
        - Wklej opis każdego wymienionego obiektu słowo w słowo do promptu.
        - Ubranie: postać nosi swój zwykły strój, chyba że tekst mówi inaczej. Gdy ma na sobie
          coś innego, użyj (lub zarejestruj) obiekt "outfit" nazwany od postaci, np. "Mara — wedding gown",
          wklej go w miejsce zwykłego stroju i utrzymuj na każdym obrazie tego odcinka historii.
        - Zachowuj ciągłość miejsc: obraz w miejscu już pokazanym ponownie używa obiektu tego miejsca — tego samego
          układu, mebli i źródeł światła.
        """;

    public override string NegativePromptSupport(double cfg) => cfg <= 1.0
        ? "model obrazów ignoruje je przy obecnych ustawieniach (CFG 1.0), więc nie mają żadnego efektu. " +
          "Zostaw je puste lub minimalne; wszystko trzeba osiągnąć promptem."
        : "model obrazów je stosuje, ale tylko słabo — używaj ich jako opcjonalnego dodatkowego zabezpieczenia.";

    public override string VisualStyleUnset => "nie ustawiono — wybierz styl pasujący do gatunku i tonu";
    public override string NoCharacterVisuals => "(jeszcze brak opisów wizualnych postaci)";
    public override string UsualOutfitAsset(string name) => $" (zwykły strój: obiekt \"{name}\")";

    public override string CharacterVisualsUser(Book book, IEnumerable<CharacterCard> characters, string otherVisuals)
    {
        var sb = new StringBuilder();
        foreach (var c in characters)
        {
            sb.AppendLine($"### {c.Name} ({c.Role})");
            if (!string.IsNullOrWhiteSpace(c.PhysicalDescription)) sb.AppendLine($"Wygląd: {c.PhysicalDescription}");
            if (!string.IsNullOrWhiteSpace(c.Personality)) sb.AppendLine($"Osobowość: {c.Personality}");
            if (!string.IsNullOrWhiteSpace(c.Backstory)) sb.AppendLine($"Przeszłość: {c.Backstory}");
            if (!string.IsNullOrWhiteSpace(c.Notes)) sb.AppendLine($"Notatki: {c.Notes}");
            sb.AppendLine();
        }
        return $"""
            Napisz kanoniczny opis wizualny każdej z tych postaci książki "{book.Title}" ({book.Genre}).

            {sb.ToString().TrimEnd()}

            Opisy wizualne pozostałych postaci książki, dla kontrastu (nie zwracaj ich):
            {otherVisuals}

            Zwróć tablicę JSON z jednym obiektem na każdą powyższą postać, każdy dokładnie z tymi polami:
              "name" (string — dokładnie tak, jak podano wyżej),
              "visualPrompt" (string — angielska proza opisująca wyłącznie ciało postaci: widoczny wiek,
                budowę, skórę, twarz, włosy, oczy i stałe cechy charakterystyczne. Bez ubrania, bez imienia, bez stylu
                artystycznego, bez pozy czy tła. Jest wklejany słowo w słowo do każdego obrazu z tą
                postacią — także do jej portretu referencyjnego, który ma tę samą kompozycję dla całej
                obsady — więc musi być samowystarczalny i wierny opisowi postaci),
              "usualOutfit" (string — angielska proza zaczynająca się od "wearing", opisująca wyłącznie ubranie,
                obuwie i dodatki, które postać zwykle nosi: części garderoby, krój, materiały, kolory i
                detale. Stanie się jej strojem na każdym obrazie, chyba że historia ubierze ją inaczej).
            {NoNegativesRule}
            WAŻNE: zwróć WYŁĄCZNIE surową tablicę JSON. Bez ogrodzeń markdown, bez wyjaśnień poza JSON.
            """;
    }

    public override string StyleSheetUser(Book book, StoryBible? bible, string brief) =>
        $"""
        Napisz kierunek artystyczny dla wszystkich ilustracji książki "{book.Title}" ({book.Genre}).
        Założenie fabuły: {Premise(book)}
        {(bible is null ? "" : $"Świat i miejsce akcji: {bible.SettingDescription}\nCzas akcji: {bible.TimePeriod}\nTon i styl: {bible.ToneAndStyle}")}
        Wskazówki autora co do stylu wizualnego: {brief}

        Jest on dodawany słowo w słowo do każdego obrazu książki — portretów, okładki i scen — żeby wszystkie
        wyglądały jak jeden spójny zestaw tego samego artysty.
        Zwróć obiekt JSON dokładnie z tymi polami:
          "style" (string — angielska proza opisująca wyłącznie wygląd: medium, technikę, linię i fakturę,
            paletę kolorów, ogólne oświetlenie i nastrój. Bez tematu, bez postaci, bez kompozycji),
          "portraitFraming" (string — po angielsku: kompozycja portretu referencyjnego każdej postaci, identyczna
            dla całej obsady: kadr, poza, kąt kamery, tło i oświetlenie. Bez wyglądu, bez stylu artystycznego),
          "negativePrompt" (string — po angielsku: opcjonalne dodatkowe zabezpieczenie z listą tego, czego nie powinien zawierać żaden obraz;
            sam styl musi już bez niego utrzymać każdy obraz na właściwym torze. Może być pusty).
        {NoNegativesRule}
        WAŻNE: zwróć WYŁĄCZNIE surowy obiekt JSON. Bez ogrodzeń markdown, bez wyjaśnień poza JSON.
        """;

    public override string ChapterIllustrationsUser(
        Book book, Chapter chapter, IReadOnlyList<string> paragraphs, string characterVisuals, string otherIllustrations,
        int imagesPerChapter = ImageGenDefaults.ImagesPerChapter, string? visualAssets = null,
        string? previousIllustrations = null) =>
        $"""
        Zaplanuj ilustracje do rozdziału {chapter.Number}: "{chapter.Title}" książki "{book.Title}".
        Zaplanuj dla tego rozdziału tyle ilustracji: {imagesPerChapter}, wybierając jego najbardziej uderzające, przełomowe momenty.
        Ta liczba to wskazówka, nie sztywny limit: zaplanuj więcej, gdy rozdział naprawdę tego potrzebuje — na przykład
        kilka odrębnych punktów zwrotnych, których nie uniesie {imagesPerChapter} obraz(ów) — a mniej lub wcale, gdy
        w rozdziale jest mniej do zilustrowania.
        Każdy obraz umieszczany jest zaraz po akapicie, który ilustruje.

        Kanoniczne opisy wizualne postaci (kopiuj słowo w słowo do każdego promptu, w którym występują):
        {characterVisuals}

        Zarejestrowane obiekty wizualne — powracające rekwizyty, stroje, miejsca, stworzenia i pojazdy (kopiuj nazwę i
        opis słowo w słowo za każdym razem, gdy obraz pokazuje jeden z nich):
        {visualAssets ?? NoneYet}

        Najnowsze ilustracje przed tym rozdziałem (zachowaj ciągłość strojów, przedmiotów i miejsc,
        chyba że historia je zmieniła):
        {previousIllustrations ?? NoneLabel}

        Ilustracje zaplanowane już dla innych rozdziałów (nie powtarzaj tego samego obrazu):
        {otherIllustrations}

        Tekst rozdziału, akapity ponumerowane [N]:
        {NumberParagraphs(paragraphs)}

        Zwróć obiekt JSON {"{"}"illustrations": [...]{"}"}, w którym każdy element ma dokładnie te pola, w tej kolejności:
          "paragraphNumber" (integer — [N] akapitu, po którym następuje obraz),
          "anchorText" (string — krótki zwrot skopiowany dokładnie, znak po znaku, z tego akapitu),
          "caption" (string — jednowierszowy podpis po polsku),
          "characters" (tablica stringów — imiona wszystkich pokazanych postaci),
          "focusCharacter" (string — imię postaci, na której skupia się obraz, lub pusto),
          "assets" (tablica obiektów {"{"}"name", "kind", "description"{"}"} — każdy pokazany powracający obiekt;
            kind to jedno z "object", "outfit", "location", "creature", "vehicle", "other"),
          "prompt" (string — pełny prompt obrazu, po angielsku),
          "negativePrompt" (string — opcjonalne dodatkowe zabezpieczenie, po angielsku; może być pusty),
          "orientation" ("portrait" | "landscape" | "square").
        {VisualContinuityRule}
        {NoNegativesRule}
        WAŻNE: zwróć WYŁĄCZNIE surowy obiekt JSON. Bez ogrodzeń markdown, bez wyjaśnień poza JSON.
        """;

    public override string CoverUser(Book book, StoryBible? bible, string synopses, string characterVisuals,
        string? visualAssets = null) =>
        $"""
        Zaprojektuj ilustrację okładki książki "{book.Title}" ({book.Genre}).
        Założenie fabuły: {Premise(book)}
        {(bible is null ? "" : $"Tematy: {bible.Themes}\nCzas akcji: {bible.TimePeriod}")}

        Streszczenia rozdziałów:
        {synopses}

        Kanoniczne opisy wizualne postaci (kopiuj słowo w słowo do promptu dla każdej pokazanej):
        {characterVisuals}

        Zarejestrowane obiekty wizualne — powracające rekwizyty, stroje, miejsca, stworzenia i pojazdy (kopiuj nazwę i
        opis słowo w słowo za każdym razem, gdy okładka pokazuje jeden z nich):
        {visualAssets ?? NoneYet}

        Czy okładka pokazuje napis z tytułem, decydujesz ty; jeśli tak, zapisz go dokładnie "{book.Title}".
        Zwróć obiekt JSON dokładnie z tymi polami, w tej kolejności:
          "characters" (tablica stringów — imiona wszystkich pokazanych postaci),
          "focusCharacter" (string — imię postaci, na której skupia się okładka, lub pusto),
          "assets" (tablica obiektów {"{"}"name", "kind", "description"{"}"} — każdy pokazany powracający obiekt;
            kind to jedno z "object", "outfit", "location", "creature", "vehicle", "other"),
          "prompt" (string, po angielsku), "negativePrompt" (string — opcjonalne dodatkowe zabezpieczenie, po angielsku; może być pusty),
          "orientation" ("portrait" | "landscape" | "square").
        {VisualContinuityRule}
        {NoNegativesRule}
        WAŻNE: zwróć WYŁĄCZNIE surowy obiekt JSON. Bez ogrodzeń markdown, bez wyjaśnień poza JSON.
        """;

    // ══ RAG queries ════════════════════════════════════════════════════════════

    public override string RagCharacters(IReadOnlyList<string> characterNames) =>
        characterNames.Count > 0
            ? $"postać wygląd opis osobowość {string.Join(' ', characterNames)}"
            : "postać wygląd opis osobowość przeszłość";

    public override string RagLocations(string outline) =>
        $"miejsce okolica otoczenie opis {outline}";

    public override string RagThreads(IReadOnlyList<string> threadNames, string outline) =>
        threadNames.Count > 0
            ? $"wątek fabularny wydarzenia zapowiedź {string.Join(' ', threadNames)}"
            : $"fabuła wydarzenia kolejność zapowiedź {outline}";


    public override IReadOnlyList<string> RagChecker =>
    [
        "postać opis wyglądu wygląd wiek imię przeszłość",
        "oś czasu daty przeszłość przyszłość kolejność wydarzeń",
        "miejsce okolica otoczenie opis",
    ];
}
