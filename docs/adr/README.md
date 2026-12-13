# Architecture Decision Records (ADR)

Her dokumenterer vi de vigtige arkitekturbeslutninger i forken: hvad vi valgte, hvorfor, og hvad det koster.

## Regler
- Én beslutning pr. fil, nummereret fortløbende: `NNNN-kort-titel.md`.
- En accepteret ADR rettes ikke i indhold. Ændrer vi mening, skriver vi en **ny** ADR og sætter den gamles status til `Erstattet af NNNN`.
- Status er `Foreslået`, indtil gruppen har godkendt den (fx på et gruppemøde eller i PR'en).
- Hold dem korte: Kontekst → Alternativer → Beslutning → Konsekvenser.

## Oversigt

| #    | Titel | Status |
|------|-------|--------|
| [0001](0001-events-er-faktum-ikke-kommandoer.md) | Events er faktum, ikke kommandoer | Foreslået |
| [0002](0002-hybrid-payload-i-events.md) | Hybrid payload: eventet bærer det, QC's oversigt skal bruge | Foreslået |
| [0003](0003-eventid-og-revision-pr-release.md) | EventId til idempotens og Revision pr. release til rækkefølge | Foreslået |
| [0004](0004-qc-afgoerelse-er-endelig-pr-revision.md) | QC's afgørelse er endelig pr. revision | Foreslået |
