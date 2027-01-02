• Snimljena putanja iz AutoRoutera sada nosi i koja polovica stroja radi. AgOpen na tim prolazima drži ostale sekcije ugašene. Za stari spremljeni plan otvori AutoRouter i ponovno ga preuzmi.
• AutoRouter v213: široki stroj (9 m i više) vozi ravno dok cijela širina ne dođe do uvratine, pa tek onda okreće, gdje za to ima mjesta do međe.

Verzija 0.1.222
• AutoRouter v212: široki stroj (9 m i više) iz prolaza uz uski krak polja vozi ravno u njega, bez uvratine na rezu. Tamo radi jedna polovica sekcija, natrag druga (MELINJAK na 15 m: 10L spojen s 19 i 20).
• Prolaz koji jednom polovicom ide po već obrađenom ima uključenu samo drugu polovicu sekcija.

Verzija 0.1.221
• AutoRouter v211: za široki stroj (9 m i više) uvratina ima najviše 2 prolaza. Ako je „Broj prolaza“ na 3 ili 4, sam se prebaci na auto (npr. MELINJAK na 15 m, gdje je uvratina bila 45 m). Za uski stroj vrati se tvoj broj.

Verzija 0.1.220
• AutoRouter v210: vanjski rubovi polja (ljubičaste crtkane crte) spremaju se uz polje i isti su za svaku širinu stroja. Prvi prolaz ide točno pola širine od njih.
• Klin uklj: prolazi bolje prate obje međe, i gdje je međa savijena (ĐUREVČICA KRAJ KRALJEVOG, BAČANJKA). Kut koji strši sa strane dobiva svoje prolaze paralelne s njegovom međom, a manje je petlji u sredini polja.
• MELINJAK: klin i u gornjem dijelu, rez ostaje isti i na 15 m, manje praznih vožnji kod usjeka.
• Široki strojevi (11 i 15 m): na većini polja ostaje jednako ili manje neobrađenog. Polja koja na 15 m nisu dobila plan sada ga dobiju (FINTIŠĆE, SSS).

Verzija 0.1.219
• AutoRouter v209: „Klinasto polje“ i „Podijeli polje“ pamte se posebno za svako polje. Izbor s jednog polja više ne prelazi na drugo (npr. BAČANJKA), ostala polja su na auto.
• Široki stroj i klin: prolaz uz među ide preko kuta do kraja polja, prije je na pola stao (PODLUŽJE ŠPANICKINO na 11 m).

Verzija 0.1.218
• AutoRouter v208: radna širina je najviše 25 m. Ako se slučajno upiše više (npr. 115 umjesto 15), vraća se na 25.

Verzija 0.1.217
• Plan se sprema uz polje posebno za svaki stroj. Kad otvoriš polje ili promijeniš priključak, preuzme se plan tog stroja bez računanja. Ako ga još nema, izračuna se jednom u pozadini i spremi.
• AutoRouter v207: rez polja se više ne pomiče. Jednom izračunat vrijedi za sve širine, klin i zbijanje; mijenja se samo tipkom „Izračunaj rez polja iznova“.
• Uski krak sa širokim strojem: trag traktora ostaje isti kao za punu širinu, a radi samo lijeva ili desna polovica stroja, jedna u odlasku i druga u povratku.

Verzija 0.1.216
• AutoRouter v206: rez polja, smjer i klin spremaju se uz polje i isti su za svaku širinu stroja. Druga širina (npr. 11 ili 15 m) samo prilagodi prolaze pa se plan brže izračuna. Novi rez samo na tipku „Izračunaj rez polja iznova“.
• Gdje je polje ili krak preuzak za široki stroj, vozi se s pola zahvata, tamo i natrag (npr. desni krak na MELINJAKU na 15 m).
• Široki strojevi: prolaz uz među više ne zavija krivo oko uvučenog kuta, a uvratina je ucrtana i na uskim krajevima polja.

Verzija 0.1.215
• AutoRouter v205: podijeljeno polje više ne ide preko međe. Dio polja je na blagom zavoju međe išao ravno, do 1 m izvan nje (npr. MELINJAK), sad prati pravu među.
• Crveno „neobrađeno“ više se ne prikazuje tamo gdje prolaze uvratine, jer se one obrađuju posebno.

Verzija 0.1.214
• Sigurno spremanje polja i radnji: datoteka se prvo cijela zapiše u privremenu, zatim zamijeni staru, a prethodna ostaje kao kopija (npr. Boundary.txt.bak). Nestanak struje više ne ostavlja pola datoteke.
• AutoRouter v204: ispod „Računato“ piše koliko traje svaki korak (prolazi, redoslijed, okreti, putanja traktora, spajanje dijelova…). Planovi su isti kao prije.

Verzija 0.1.213
• AutoRouter v203: dok se plan računa, preko karte stoji veliki natpis „Računam…“ sa sekundama.

Verzija 0.1.212
• AutoRouter v202: rotobrana više ne mijenja okrete, voze se uz među kao i bez nje. Uvratina je za jedan prohod šira, a stroj se diže i spušta na tom rubu, dok traktor još vozi ravno. Tako uz uvratinu ne ostaju trokuti.

Verzija 0.1.211
• AutoRouter v201: na suženju uz ravan rez uvratina je jednako široka kao na ostatku polja, a trake u sredini suženja su kraće. Dodatni prolaz uz tu među više ne treba.

Verzija 0.1.210
• AutoRouter v200: ravan rez ostaje i kad je zbijanje isključeno. Na suženju uz ravan rez dodan je prolaz uz među, da kut ne ostane neobrađen.
• Podijeljeno polje se računa brže, pogotovo kad se nakon prvog plana promijeni postavka.

Verzija 0.1.209
• AutoRouter v199: ravan rez na suženju radi s priključkom na bilo kojoj udaljenosti iza osovine (na MELINJAKU je s 2,5 m ostajao kos). Uz među kraka po potrebi ide dodatni prohod.
• Podijeljeno polje se računa brže: dijelovi se računaju istovremeno.

Verzija 0.1.208
• AutoRouter v198: polje se na suženju reže ravno, u produžetku međe, a ne koso od ugla do ugla. Rez koji samo prepolovi duge trake se izostavlja (npr. MELINJAK).

Verzija 0.1.207
• Početak plana: program unaprijed izračuna i spremi dva plana, s početkom na jednoj i na drugoj uvratini. Play uzme bliži i kreće od trake 1, bez ponovnog računanja.
• AutoRouter uvijek uzima širinu priključka iz programa (v197).

Verzija 0.1.206
• AutoRouter v196, široki strojevi (rasipač, prskalica, od 9 m): „auto“ uzima samo onoliko uvratine koliko traktor treba za okret, na 11 i 15 m obično jednu. Više samo gdje bi traktor inače izašao preko međe.
• Kratka polja s 11 i 15 m (npr. RACELJNJAK): prolazi kroz sredinu više se ne izostavljaju.
• Uski krak polja s 15 m broji se kao neobrađen, pa se polje podijeli i krak prođe dvaput po pola širine.

Verzija 0.1.205
• AutoRouter v195, podjela polja: kad rez ostavi rupu, isproba i manje rezova i uzme bolji plan (MELINJAK PLUS KRCI u klin: neobrađeno oko 3 m² umjesto oko 1500 m²).
• Široki strojevi (rasipač, prskalica, od 9 m): krak ili polje uže od radne širine prođe se dvaput po pola širine.
• Uska polja s 11 i 15 m više ne javljaju „Nijedan prolaz ne stane u polje“.
• Široki strojevi: neka polja računala su se više od minute, sad nekoliko sekundi.

Verzija 0.1.204
• AutoRouter: otvoreno polje računa se odmah nakon otvaranja, a svaki izračunati plan se pamti, pa se za iste opcije ne računa ponovno.
• Dok je AutoRouter otvoren, karta iza njega se skoro ne crta, pa računalo ima više snage za izračun.
• Uvratina se sama prebaci na drugu samo dok je autopilot isključen, da crta ne skoči pod traktorom u vožnji.
• Strelica dolje skriva samo donje tipke: Zatvori polje i Obriši obrađeno ostaju.

Verzija 0.1.203
• Prozori (Konfiguracija i svi ostali): uvijek stanu na ekran i imaju X gore, i na slabijem tabletu i na svakom jeziku.
• Prozori više ne bljeskaju bijelo pa crno: pokažu se tek kad su gotovi.

Verzija 0.1.201
• Kad traktor stoji u nekoj traci (dugi pritisak na broj, ili „najbliža točka“ i Play), plan se ponovno izračuna od te trake: ona postaje traka 1, zatim idu sve neobrađene, a obrađene preskače. Nema više plave crte preko polja.
• Pomak karte (strelice): X sad stvarno ostavi pomak. U 0.1.200 ga je brisao kao i crvena tipka.
• Poruke iskaču odmah do stisnute tipke i uvijek su unutar prozora programa. Pitanja (OK / odustani) su u sredini prozora programa.
• Tipka za smjer putanje (A/B): piše da je smjer okrenut, a na karti pokaže odakle sad kreće i kamo vozi.

Verzija 0.1.200
• Pomak karte (strelice): program ga pamti i nakon gašenja. X zatvara prozorčić i pomak ostaje, crvena tipka u sredini poništava pomak.
• Tipka za odabir početka putanje: na karti se pokaže odakle kreće (zelena točka sa strelicom smjera i crtkana crta od traktora), a poruka kaže koja je traka i koliko je daleko. Bira se početak, zadnje zaustavljanje ili najbliža točka.

Verzija 0.1.199
• Mali ekran (tablet): stupac tipki linije vođenja (Ref, isključi, popis, dodaj, crtaj…) stane cijeli.

Verzija 0.1.198
• Popravljeno: prozori s pitanjem (brisanje obrađenog, promjena vozila i priključka, zatvaranje polja) zatvarali su se sami i sve je bilo prekinuto.

Verzija 0.1.197
• AutoRouter: broj prolaza uvratine bira se tipkama 1, 2, 3, 4 i auto, a brojevi imaju velike tipke − i +. Računanje više ne blokira prozor i novi izbor odmah prekida staro računanje.
• Mali ekran (tablet): glavni prozor stane iznad trake Windowsa pa se vide i donje tipke, a dugački izbornici imaju manja slova da stanu cijeli. Tipke putanje više nisu nabijene ni odrezane kad je lijevi izbornik otvoren.
• Svi prozori s tipkama imaju X gore desno. X radi isto što i tipka za izlaz u tom prozoru.
• Mali ekran (tablet): prozor koji je veći od ekrana, npr. Konfiguracija, sam se smanji zajedno s tipkama, pa se vide i Spremi i Izlaz.
• Prilaz traci: traktor više ne napravi puni krug kad stoji malo sa strane ispred početka, ako ima mjesta za blagu krivulju.
• Prikaz tipki (Uredi): ponovno uključene tipke donje trake pojave se odmah, bez ponovnog pokretanja.
• Tipka R (AutoRouter) je siva dok je uključena linija vođenja. Klik na sivu prebacuje na spremljenu putanju i gasi liniju, AutoRouter se ne otvara. AutoRouter se otvara kad je R u boji ili kad putanje nema.
• Kontura i putanja također više nisu uključene zajedno.
• Plan bez suvišnih petlji: gdje bi traktor vozio puni krug, okrene se s vožnjom unatrag ako ima mjesta. Za to treba ponovno izračunati plan.
• Simulator: tipka naprijed uvijek vozi naprijed. Prije je traktor znao ostati okrenut za 180°, pa se vožnja naprijed prikazivala kao vožnja unatrag.

Verzija 0.1.196
• Kreće se s kraja polja na kojem stojiš: Play na početku plana ili dugi pritisak na broj trake. Ako je traktor na drugom kraju, plan se okrene: iste trake, a svi okreti se preračunaju za novi smjer.
• Linija vođenja i putanja više nisu uključene zajedno: kad uključiš jednu, druga se ugasi i nestane s karte. AutoTrack više ne vraća liniju dok je uključena putanja.
• Ako je tipka A skrivena (Uredi), pojavi se sama kad je uključena linija vođenja, a putanja je učitana. Klik na nju vraća na putanju.
• Klinasto polje: kad između lijevih i desnih traka ostane veća praznina, plan doda još jednu traku po sredini. Za to treba ponovno izračunati plan.

Verzija 0.1.195
• Kad su sve preostale trake već obrađene, vožnja po planu se sama završi na kraju trake. Ako je sve obrađeno prije starta, ne kreće.
• Kad vožnja završi, putanja se sama isključi i nestane s karte. Ostaje spremljena: tipka A je ponovno uključi.

Verzija 0.1.194
• Linija vođenja i spremljena putanja: klik na sivu tipku prebacuje na nju, a druga se sama ugasi. Putanja se nastavlja gdje je stala, a vraća se linija koja je bila zadnja.
• Dugi pritisak na broj trake radi i kad je uključena linija vođenja (uvratina): linija se ugasi, a traktor kreće na tu traku.

Verzija 0.1.193
• Kad nema AB linije, gore se više ne ispisuje „AB Linija: Nema linija za navođenje“, nego ime polja.

Verzija 0.1.192
• Opis „Što je novo“ je na hrvatskom i pokazuje i nekoliko prethodnih verzija.

Verzija 0.1.191
• Dugi pritisak na broj trake: traktor se navodi na tu traku i plan se nastavlja od nje.
• Brojevi traka uz uvratinu su uvijek uspravni.
• Program za ažuriranje je na hrvatskom.

Verzija 0.1.189
• Brojevi se vide i za trake koje završavaju prije reda s brojevima.
• Red s brojevima ne ide preko traktora.
• Sat je ispod nagiba.

Verzija 0.1.188
• Brojevi traka se pomiču s poljem i dok traktor vozi prema početku plana.

Verzija 0.1.187
• Crta uvratine dolazi izravno iz plana, ista je kao u AutoRouteru. Polje treba ponovno spremiti s „Spremi u AgOpen“.
• Dok se traktor okreće, brojevi traka stoje uz uvratinu.
• Verzija programa piše u prozoru Pomoć.
• Program za ažuriranje nudi izdanja iz ovog repozitorija.
