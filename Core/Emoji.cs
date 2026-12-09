namespace Nova.Core;

/// <summary>Emoji and symbols searchable after ":" (":serce", ":ok", ":strzalka").</summary>
public static class Emoji
{
    public sealed record Entry(string Char, string Name, string Keywords);

    // char | Polish name | extra keywords (Polish without diacritics + English)
    private const string Data = """
        😀|uśmiech|buzka radosc smile happy grin
        😂|płacz ze śmiechu|smiech lol haha joy tears
        🤣|turlam się ze śmiechu|smiech rofl
        😊|zadowolony|usmiech rumience blush happy
        😍|zakochany|serce oczy love heart eyes
        🥰|uwielbiam|serca love
        😘|całus|buziak kiss
        😎|luzak|okulary cool sunglasses
        🤔|myślę|hmm zastanawiam think thinking
        😉|oczko|mrugniecie wink
        🙂|lekki uśmiech|slight smile
        🙃|do góry nogami|upside down ironia
        😅|nerwowy śmiech|pot uff sweat
        😆|śmiech|laugh xd
        😇|aniołek|anioł angel innocent
        🤩|zachwyt|gwiazdy star struck wow
        🥳|impreza|urodziny party celebrate
        😏|chytry uśmiech|smirk
        😐|bez wyrazu|neutral meh
        😑|bez słów|expressionless
        🙄|przewracam oczami|eye roll
        😬|grymas|ups grimace awkward
        😴|śpię|sen spanie sleep tired zzz
        😪|śpiący|zmeczony sleepy
        🤤|ślinię się|glod drool
        😋|pycha|smaczne yum tasty
        😛|język|tongue
        🤪|szalony|wariat crazy zany
        🤫|cicho|sza secret shush
        🤭|ups|chichot oops giggle
        🤐|buzia na kłódkę|zip secret
        🤯|szok|wybuch glowy mind blown
        😳|zawstydzony|flushed wstyd
        🥺|proszę|smutne oczy pleading puppy
        😢|smutny|lza sad cry
        😭|płaczę|placz sob crying
        😤|zły|zlosc parowa angry huff
        😠|wkurzony|zlosc angry mad
        😡|wściekły|zlosc rage
        🤬|przekleństwa|cursing
        😱|przerażony|krzyk scream fear
        😨|wystraszony|strach fearful
        😰|zestresowany|stres anxious
        🤢|niedobrze|mdlosci nauseated sick
        🤮|wymioty|vomit
        🤒|chory|goraczka sick ill
        🤧|katar|kichanie sneeze
        😷|maseczka|mask chory
        🥶|zimno|mroz cold freezing
        🥵|gorąco|upal hot
        🤓|kujon|nerd okulary
        🧐|monokl|ciekawe monocle
        😈|diabełek|devil evil
        💀|czaszka|smierc dead skull
        👻|duch|ghost boo
        🤖|robot|bot ai
        👽|kosmita|alien ufo
        💩|kupa|poop
        🤡|klaun|clown
        👍|kciuk w górę|ok tak dobrze like thumbs up yes
        👎|kciuk w dół|nie zle dislike thumbs down no
        👌|ok|dobrze super okay perfect
        ✌️|pokój|victory peace dwa
        🤞|trzymam kciuki|powodzenia fingers crossed luck
        🤘|rock|metal horns
        🤙|zadzwoń|call me shaka
        👋|cześć|pa hej machanie wave hello hi bye
        👏|brawo|oklaski clap applause
        🙌|hura|radosc hooray raise hands
        🙏|proszę|dziekuje modlitwa pray please thanks
        🤝|umowa|uscisk handshake deal
        💪|siła|moc biceps strong muscle
        👀|patrzę|oczy eyes look
        🧠|mózg|brain
        ❤️|serce|milosc love heart czerwone red
        🧡|pomarańczowe serce|orange heart
        💛|żółte serce|yellow heart
        💚|zielone serce|green heart
        💙|niebieskie serce|blue heart
        💜|fioletowe serce|purple heart fiolet
        🖤|czarne serce|black heart
        🤍|białe serce|white heart
        💔|złamane serce|broken heart
        💕|serduszka|two hearts love
        💯|sto procent|100 hundred perfect
        🔥|ogień|fire hot lit
        ✨|iskry|blask sparkles magic
        ⭐|gwiazda|star
        🌟|świecąca gwiazda|glowing star
        ⚡|błyskawica|prad zap lightning
        💥|wybuch|boom bang
        🎉|gratulacje|impreza tada party confetti
        🎊|konfetti|confetti
        🎁|prezent|gift present
        🎂|tort|urodziny cake birthday
        🎄|choinka|swieta christmas tree
        🎅|mikołaj|swieta santa
        ❄️|płatek śniegu|snieg zima snow
        ☃️|bałwan|snowman zima
        ☀️|słońce|sun sunny
        🌧️|deszcz|rain
        ⛈️|burza|storm thunder
        🌈|tęcza|rainbow
        🌙|księżyc|noc moon night
        🌍|ziemia|swiat earth globe world
        🐶|pies|piesek dog
        🐱|kot|kotek cat
        🐭|mysz|mouse
        🦊|lis|fox
        🐻|miś|niedzwiedz bear
        🐼|panda|panda
        🐸|żaba|frog
        🐵|małpa|monkey
        🦄|jednorożec|unicorn
        🐍|wąż|python snake
        🦋|motyl|butterfly
        🌸|kwiat wiśni|kwiat flower blossom
        🌹|róża|rose kwiat
        🌲|drzewo|choinka las tree
        🍕|pizza|pizza
        🍔|burger|hamburger
        🍟|frytki|fries
        🌭|hot dog|hotdog
        🍩|pączek|donut
        🍪|ciastko|cookie
        🍫|czekolada|chocolate
        🍎|jabłko|apple
        🍌|banan|banana
        🍓|truskawka|strawberry
        🍉|arbuz|watermelon
        ☕|kawa|coffee tea herbata
        🍺|piwo|beer
        🍷|wino|wine
        🥤|napój|drink cola
        ⚽|piłka nożna|pilka football soccer
        🏀|koszykówka|basketball
        🎮|gra|gry pad gaming game controller
        🎧|słuchawki|muzyka headphones music
        🎵|nuta|muzyka music note
        🎬|film|klaps movie
        📷|aparat|zdjecie camera photo
        💻|laptop|komputer computer
        🖥️|monitor|komputer desktop pc
        📱|telefon|smartfon phone mobile
        ⌨️|klawiatura|keyboard
        🖱️|myszka|mouse komputer
        💾|dyskietka|zapisz save floppy
        📁|folder|katalog folder
        📄|dokument|plik document file
        📝|notatka|notes pisanie memo note
        📌|pinezka|przypnij pin
        📎|spinacz|zalacznik paperclip
        ✏️|ołówek|pencil edytuj
        📅|kalendarz|data calendar date
        ⏰|budzik|alarm przypomnienie clock
        ⏳|klepsydra|czas czekam hourglass wait
        🔒|kłódka|zamkniete lock bezpieczne
        🔑|klucz|haslo key
        🔍|lupa|szukaj search
        💡|żarówka|pomysl idea bulb
        🔔|dzwonek|powiadomienie bell notification
        📢|ogłoszenie|megafon announcement
        💬|dymek|wiadomosc chat message
        📧|e-mail|mail poczta email
        💰|pieniądze|kasa money bag
        💸|wydatki|pieniadze money
        🏆|puchar|wygrana trophy win
        🥇|złoty medal|pierwsze miejsce gold medal first
        🚀|rakieta|start launch rocket
        ✈️|samolot|podroz plane travel
        🚗|samochód|auto car
        🚲|rower|bike
        🏠|dom|home house
        🏫|szkoła|school
        ⚠️|uwaga|ostrzezenie warning
        ⛔|zakaz|stop no entry
        🚫|zabronione|nie prohibited
        ❗|wykrzyknik|wazne exclamation
        ❓|pytajnik|pytanie question
        ✅|zrobione|gotowe ok tak check done yes
        ☑️|zaznaczone|checkbox check
        ✔️|ptaszek|check mark
        ❌|krzyżyk|nie x wrong cross no
        ➕|plus|dodaj plus
        ➖|minus|minus
        🟣|fioletowe kółko|purple circle
        🔴|czerwone kółko|red circle
        🟢|zielone kółko|green circle
        🟡|żółte kółko|yellow circle
        🔵|niebieskie kółko|blue circle
        ⚪|białe kółko|white circle
        ⚫|czarne kółko|black circle
        🇵🇱|Polska|flaga poland pl flag
        →|strzałka w prawo|strzalka arrow right
        ←|strzałka w lewo|strzalka arrow left
        ↑|strzałka w górę|strzalka arrow up
        ↓|strzałka w dół|strzalka arrow down
        ⇒|wynika|strzalka implies arrow
        ↔|w obie strony|strzalka arrow both
        •|kropka wypunktowania|bullet punkt
        …|wielokropek|kropki ellipsis
        —|myślnik|pauza em dash
        –|półpauza|en dash
        „|cudzysłów otwierający|polski cudzyslow quote
        ”|cudzysłów zamykający|cudzyslow quote
        «|cudzysłów francuski|guillemet
        °|stopień|stopnie degree temperatura
        ±|plus minus|okolo plus minus
        ×|razy|mnozenie times multiply
        ÷|dzielenie|divide
        ≈|około|w przyblizeniu approx
        ≠|różne|nie rowna sie not equal
        ≤|mniejsze lub równe|less equal
        ≥|większe lub równe|greater equal
        ∞|nieskończoność|infinity
        √|pierwiastek|sqrt root
        π|pi|pi
        ²|do kwadratu|potega squared
        ³|do sześcianu|potega cubed
        ½|połowa|pol half
        €|euro|waluta euro
        £|funt|waluta pound
        $|dolar|waluta dollar
        ©|copyright|prawa autorskie
        ®|zastrzeżony znak|registered
        ™|znak towarowy|trademark tm
        §|paragraf|section
        ¶|akapit|pilcrow
        ✓|haczyk|check ptaszek
        ✗|krzyżyk znak|x cross
        ★|gwiazdka|star
        ♥|serce znak|heart
        ⌘|command|mac cmd
        ⌥|option|mac alt
        ⇧|shift|shift
        ⏎|enter|return
        """;

    private static List<(Entry Entry, string Name, string Keys)>? _all;

    private static List<(Entry, string, string)> All => _all ??= Data
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(l => l.Split('|'))
        .Where(p => p.Length == 3)
        .Select(p => (new Entry(p[0], p[1], p[2]), Text.Norm(p[1]), Text.Norm(p[1] + " " + p[2])))
        .ToList();

    public static List<Entry> Search(string query, int max)
    {
        var q = Text.Norm(query.Trim());
        if (q.Length == 0) return All.Take(max).Select(x => x.Item1).ToList();
        return All
            .Select(x => (x.Item1, Score: Math.Max(Text.Score(q, x.Item2) + 50, Text.Score(q, x.Item3))))
            .Where(x => x.Score > 50)
            .OrderByDescending(x => x.Score)
            .Take(max)
            .Select(x => x.Item1)
            .ToList();
    }
}
