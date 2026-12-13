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

MusicCatalog bruger afgørelsen med én atomisk, betinget UPDATE:

```sql
UPDATE "Release" SET "Status" = @nyStatus
WHERE "Id" = @releaseId AND "Revision" = @revision AND "Status" IN ('ReadyForQc', 'InQc');
```

0 rækker = dublet eller ældre revision → ack og log, ikke requeue.

## Konsekvenser
- ✅ Ingen ProcessedEvents-tabel i MusicCatalog: status + revision afgør, om afgørelsen er brugt.
- ✅ Ingen *lost update* mellem forbruger-replikaer: tjek og skriv sker i én sætning, og Postgres låser rækken.
- ✅ Withdraw passer ind som en tredje endelig afgørelse fra QC, hvis det implementeres.
- ⚠️ QC skal selv sikre, at der kun sendes én afgørelse pr. revision.
- ⚠️ Det betingede UPDATE går uden om domænemodellen (`Release`-entiteten). Reglen skal derfor dokumenteres og testes for sig.
