• AutoRouter v206: rez polja, smjer i klin spremaju se uz polje i isti su za svaku širinu stroja. Druga širina (npr. 11 ili 15 m) samo prilagodi prolaze pa se plan brže izračuna. Novi rez samo na tipku „Izračunaj rez polja iznova“.
• Gdje je polje ili krak preuzak za široki stroj, vozi se s pola zahvata, tamo i natrag (npr. desni krak na MELINJAKU na 15 m).
• Široki strojevi: prolaz uz među više ne zavija krivo oko uvučenog kuta, a uvratina je ucrtana i na uskim krajevima polja.

Verzija 0.1.19
• AutoRouter v205: podijeljeno polje više ne ide preko međe. Dio polja je na blagom zavoju međe išao ravno, do 1 m izvan nje (npr. MELINJAK), sad prati pravu među.
• Crveno „neobrađeno“ više se ne prikazuje tamo gdje prolaze uvratine, jer se one obrađuju posebno.
• Snimljena putanja sprema se sigurno: prvo u privremenu datoteku, zatim zamjena, a prethodna ostaje kao RecPath.txt.bak.
• AutoRouter v204: ispod „Računato“ piše koliko traje svaki korak (prolazi, redoslijed, okreti, putanja traktora, spajanje dijelova…). Planovi su isti kao prije.

Verzija 0.1.17
• AutoRouter v203: dok se plan računa, preko karte stoji veliki natpis „Računam…“ sa sekundama.

Verzija 0.1.16
• AutoRouter v202: rotobrana više ne mijenja okrete, voze se uz među kao i bez nje. Uvratina je za jedan prohod šira, a stroj se diže i spušta na tom rubu, dok traktor još vozi ravno. Tako uz uvratinu ne ostaju trokuti.

Verzija 0.1.15
• AutoRouter v201: na suženju uz ravan rez uvratina je jednako široka kao na ostatku polja, a trake u sredini suženja su kraće. Dodatni prolaz uz tu među više ne treba.

Verzija 0.1.14
• AutoRouter v200: ravan rez ostaje i kad je zbijanje isključeno. Na suženju uz ravan rez dodan je prolaz uz među, da kut ne ostane neobrađen.
• Podijeljeno polje se računa brže, pogotovo kad se nakon prvog plana promijeni postavka.

Verzija 0.1.13
• AutoRouter v199: ravan rez na suženju radi s priključkom na bilo kojoj udaljenosti iza osovine (na MELINJAKU je s 2,5 m ostajao kos). Uz među kraka po potrebi ide dodatni prohod.
• Podijeljeno polje se računa brže: dijelovi se računaju istovremeno.

Verzija 0.1.12
• AutoRouter v198: polje se na suženju reže ravno, u produžetku međe, a ne koso od ugla do ugla. Rez koji samo prepolovi duge trake se izostavlja (npr. MELINJAK).
• Početak plana: unaprijed se izračunaju i spreme dva plana, s početkom na jednoj i na drugoj uvratini. Vožnja uzme bliži i kreće od trake 1, bez ponovnog računanja.
• AutoRouter uvijek uzima širinu priključka iz programa.

Verzija 0.1.10
• AutoRouter v196, široki strojevi (rasipač, prskalica, od 9 m): „auto“ uzima samo onoliko uvratine koliko traktor treba za okret, na 11 i 15 m obično jednu. Više samo gdje bi traktor inače izašao preko međe.
• Kratka polja s 11 i 15 m (npr. RACELJNJAK): prolazi kroz sredinu više se ne izostavljaju.
• Uski krak polja s 15 m broji se kao neobrađen, pa se polje podijeli i krak prođe dvaput po pola širine.

Verzija 0.1.9
• AutoRouter v195, podjela polja: kad rez ostavi rupu, isproba i manje rezova i uzme bolji plan (MELINJAK PLUS KRCI u klin: neobrađeno oko 3 m² umjesto oko 1500 m²).
• Široki strojevi (rasipač, prskalica, od 9 m): krak ili polje uže od radne širine prođe se dvaput po pola širine.
• Uska polja s 11 i 15 m više ne javljaju „Nijedan prolaz ne stane u polje“.
• Široki strojevi: neka polja računala su se više od minute, sad nekoliko sekundi.

Verzija 0.1.8
• AutoRouter: kad otvoriš polje dok se u pozadini računaju druga, prvo se računa otvoreno.

Verzija 0.1.7
• Kad plan završi, uključi se najbliža uvratina. Kad dođeš na drugu uvratinu, a autopilot je isključen, prebaci se na nju.
• Strelica dolje skriva samo donje tipke. Simulator ostaje.
• Simulator ima 1x, 10x i 50x. Slabiji uređaj na 50x vozi sporije, ali ne preskače.
• AutoRouter: otvoreno polje računa se odmah nakon otvaranja, a svaki izračunati plan se pamti. Dok računa, karta iza njega ne troši uređaj.
• Mali ekran: traka simulatora, donje i bočne tipke, sat i okvir radnje više se ne preklapaju.

Verzija 0.1.6
• Radnja (Polja, Radnja): gnojidba, prskanje ili obrada, s vrstom, sredstvom, normom i bojom. Na karti piše što se radi, koliko je pokriveno i koliko je utrošeno. Sprema se uz posao, a spremanje se može isključiti.
• Planovi polja u blizini računaju se unaprijed dok traktor stoji, pa ih AutoRouter odmah pokaže. Isključuje se u Postavkama aplikacije.
• Simulator na 10x: vrijeme ide 10 puta brže, a traktor vozi istom brzinom, pa se obrađuje kao u stvarnoj vožnji.
• Karta kad je polje zatvoreno: vide se sva polja s imenima. Dodir na polje pokaže površinu, udaljenost i smjer do njega, a Otvori polje ga otvori.
• Satelitska slika na karti. Spremi kartu skine sliku svih polja za rad bez interneta.
• Karta se povećava i smanjuje s dva prsta.
• Drži tipku i napisat će što radi. Tada tipka ništa ne uključi.
• Vodi linija ili putanja, nikad oboje. Siva tipka prebacuje na drugu, spremljena putanja je spremna čim se polje otvori.
• Ispravak pomaka (ofset) ostaje zapamćen i nakon gašenja.
• Veće tipke u prozorima i crveni X svugdje. Prozori stanu na mali ekran, tipka za vođenje se uvijek vidi.
• Kad su sve trake obrađene, vožnja više ne kreće ispočetka.
• Provjeri ažuriranja otvara stranicu s novim verzijama.

Verzija 0.1.4
• Izgled kao na Windowsu: tamne tipke preko karte, lijevi stupac za polje i putanje, mala karta plana, izbornik iza tipke gore lijevo.
• Na malom ekranu tipke su same na 70 %. Mijenja se u Ekran i upozorenja, Veličina tipki.
• Strelica dolje lijevo sakrije ili pokaže donje tipke i traku simulatora.
• Brojevi traka na karti: žuto se vozi, bijelo slijedi, sivo je gotovo.
• Dugi pritisak na broj vodi traktor na tu traku. Ako treba, plan se ponovno izračuna i preskoči obrađeno.
• Tipka za početak vožnje pokaže na karti odakle kreće i koliko je daleko.
• Kad su sve trake obrađene, vožnja se sama završi.
• Prevedeno na hrvatski, i poruke.

Verzija 0.1.2
• Prva Android verzija: sve radi na tabletu, bez Windowsa.
• AutoRouter u lijevom izborniku: izračuna plan i spremi ga u polje, isti izračun kao na Windowsu.
• Vožnja po planu, i okreti unazad. Na vrhu piše NAPRIJED ili NAZAD i koliko metara do promjene smjera.
• U simulatoru sam vozi cijeli plan.
• Polja se prebace iz zipa mape Fields, stare datoteke ostaju sačuvane.
