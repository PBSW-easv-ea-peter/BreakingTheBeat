# Noter til gruppen (ikke en del af synopsen)

**Læringsmål (studieordningen, national del 2.2 Databaser):** ✅ dækket · 🟡 delvist · ❌ ikke dækket

| # | Læringsmål | | Hvordan |
|---|---|---|---|
| V1 | Forskellige databasetyper og de bagvedliggende modeller | ✅ | Dokumentmodel vs. relationel model for de samme data. |
| V2 | Et konkret databasesystems lagerorganisering og forespørgselsafvikling | ✅ | Indlejring vs. reference, dokumentet vokser. Planer i `EXPLAIN ANALYZE` og `explain("executionStats")`. |
| V3 | Et konkret databasesystems optimeringsmuligheder, herunder fordele og ulemper | ✅ | Index på `{status, submittedAt}`, status som afledt værdi (denormalisering), og prisen: den skal holdes i sync. |
| V4 | Databasespecifikke sikkerhedsproblemer og deres løsninger | 🟡 | Audit-loggen viser, hvad der blev besluttet hvornår. Bruger-ID er bevidst fravalgt (dataminimering), og egentlig sikkerhed (adgang, roller) er ikke med. Idé: QC's egen DB-bruger med least privilege. |
| V5 | Begreber og problemstillinger vedrørende skalering og datakompleksitet | 🟡 | Mange-til-mange (tracks) og dokumentvækst nævnes, men tracks er ikke bygget. |
| V6 | Samtidige transaktioner, også i distribuerede databaser | ✅ | Atomisk `updateOne` vs. ACID-transaktion. Et review, der taber et race, ændrer intet (filter på revision + status). Multi-dokument-transaktioner kræver replica set. |
| V7 | Principper for at tilgå data fra applikationer | 🟡 | MongoDB C#-driveren (repository) vs. EF Core, men det er ikke et selvstændigt punkt. |
| F1 | Analysere anvendelsesdomænet med henblik på valg af databasetype | ✅ | Adgangsmønstre A1–A6 → dokumentmodel. |
| F2 | Transformere logiske datamodeller til fysiske i forskellige databasetyper | ✅ | Samme logiske model som dokumenter i Mongo og tabeller i PostgreSQL. |
| F3 | Gennemføre optimeringen af databaser | ✅ | Index på `{status, submittedAt}`, målt før/efter. |
| F4 | Håndtere samtidige transaktioner i et konkret databasesystem | ✅ | Betinget `updateOne` (`ModifiedCount` = 0 ved et tabt race) og duplicate key ved dobbelt levering. |
| F5 | Anvende faciliteter og programmeringsmuligheder i et moderne DBMS | ✅ | `arrayFilters` (`$[p]`), `$slice`, `$push`, partial index på outbox. Relationelt evt. trigger til audit-tabellen (W37). |
| F6 | Anvende tidssvarende værktøjer til at tilgå data | 🟡 | MongoDB-driver og `explain`. Evt. MongoDB Compass. |
| K1 | Sætte sig ind i forskellige databaseteknologier | ✅ | MongoDB er ny for gruppen og sammenlignes med PostgreSQL. |
| K2 | Facilitere samarbejde om dataunderstøttelse af forretningsmål | 🟡 | Modellen er formet efter QC's arbejdsgang, og historikken er til en afløser for den QC-ansvarlige. |

**Opsummering:** 10 ✅ · 5 🟡 · 0 ❌.

- Fordelen ved B: det er det, gruppen har designet (beslutning 1–8), og det er punkt 1 i `docs/Synopse_scope.md` + den anden halvdel af #24.
- Risiko: der skal bygges en relationel model at sammenligne med. Det er mere arbejde end A.
- Withdraw slettede tidligere dokumentet. Det er rettet i #37 (`e2a2b0c`).
