# 0004: QC's afgørelse er endelig pr. revision

Status: Foreslået (2026-12-13)

## Kontekst
QC sender returevents (`ReleaseApproved`, `ReleaseReturnedForFixes`) til MusicCatalog. Begge bærer den revision, afgørelsen gælder (0003). Kunne QC sende flere afgørelser på samme revision (fx først "retur", så "godkendt" efter en fejl), ville MusicCatalog ikke kunne se, hvilken der er nyest, fordi de har samme revision og kan ankomme i vilkårlig rækkefølge.

Alternativer:
- **QC tæller også op** ved hver afgørelse: to tællere i to databaser, der kan kollidere, så snart begge sider kan handle samtidig (fx withdraw).
- **En sekvens pr. afgørelse i QC** ud over revision: virker, men løser et problem, domænet ikke har.
- **Én endelig afgørelse pr. revision.**

## Beslutning
QC's afgørelse er endelig for den indsendelse, den gælder. Er creatoren uenig, indsendes releasen igen med en ny revision. En godkendt release ændres kun via *takedown*, som er uden for scope. Fejlklik forebygges i brugerfladen (bekræftelse).

MusicCatalog bruger afgørelsen gennem aggregatet: `Release.ApplyQcDecision(revision, afgørelse)` accepterer kun, hvis releasen venter på QC (`ReadyForQc`/`InQc`) og `revision` er den aktuelle. Ellers er det en dublet eller en ældre revision → ack og log, ikke requeue.

### Samtidighed: optimistic concurrency
Med flere forbruger-replikaer giver "hent → kald metode → gem" risiko for *lost update*. `Release` får derfor et concurrency token (Postgres' `xmin`), så EF Core gemmer med `WHERE "Id" = … AND xmin = <læst værdi>`. Har en anden replika skrevet imellem, påvirkes 0 rækker, og EF kaster `DbUpdateConcurrencyException`. Handleren henter releasen igen og prøver én gang til. Nu afviser aggregatet selv, fordi status allerede er afgjort.

Fravalgt:
- **Betinget UPDATE direkte i SQL** (`WHERE "Revision" = @rev AND "Status" IN (…)`): atomisk og kortere, men reglen ligger uden for aggregatet, så invarianterne kan omgås.
- **Pessimistisk lås** (`SELECT … FOR UPDATE`): virker, men holder en lås, mens handleren arbejder, og konflikter er sjældne her.

## Konsekvenser
- ✅ Invarianterne bliver i `Release` (DDD), som i resten af MusicCatalog.
- ✅ Ingen ProcessedEvents-tabel i MusicCatalog: status + revision afgør, om afgørelsen er brugt.
- ✅ Ingen *lost update* mellem forbruger-replikaer.
- ⚠️ Retry-logik ved konflikt i handleren.
- ⚠️ QC skal selv sikre, at der kun sendes én afgørelse pr. revision.
