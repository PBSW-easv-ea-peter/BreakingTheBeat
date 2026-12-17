# 0002: Hybrid payload: eventet bærer det, QC's oversigt skal bruge

Status: Foreslået (2026-12-09)

## Kontekst
QC skal vise en oversigt over releases, der venter på review (titel, artist, type, EAN). MusicCatalog er source of truth for release-metadata. Selve reviewet sker på et snapshot af releasen, og releasen er låst for redigering, mens den er i QC.

Alternativer (Newman kap. 4, "What's in an Event?", s. 111–114):
- **Kun ID:** QC skal kalde MusicCatalog synkront for at vise oversigten. Det giver domænekobling og mange kald, og er kataloget nede, ser man kun id'er.
- **Fuld replika (fully detailed):** QC har alt, men kopien skal holdes opdateret og kan blive forældet.
- **Hybrid:** Eventet bærer præcis det, oversigten skal bruge.

## Beslutning
`ReleaseSubmitted` bærer `ReleaseId`, `Title`, `Version` og `EAN` (og `Revision`, ADR 0003). `Artist` og `Type` er udskudt: de findes ikke i eventet endnu. Reviewet bruger snapshot-logikken, ikke eventets felter.

## Konsekvenser
- ✅ QC kan vise oversigten uden synkrone kald til MusicCatalog, også når kataloget er nede.
- ✅ Oversigten kan ikke blive forældet under et review, fordi releasen er låst. En genindsendelse sender et nyt event med de nye felter.
- ⚠️ Eventet skal udvides, hvis oversigten får brug for flere felter (kontraktændring, se `SchemaVersion`).
- ⚠️ Data ligger to steder, og MusicCatalog er stadig source of truth.
