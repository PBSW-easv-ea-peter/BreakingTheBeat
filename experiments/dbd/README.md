# DBD-forsøg: QC som dokumenter eller tabeller (#24)

Sammenligner QC's dokumentmodel i MongoDB med en relationel model i PostgreSQL på de samme genererede data.

## Kør

1. Den relationelle model ligger i `sql/schema.sql` og `sql/index_a1.sql`.
2. Start databaserne: `docker compose up -d --wait`
3. Kør fra `DbdExperiment/`: `dotnet run -c Release`

Resultater og execution plans lægges i `results/`. Kun 10.000 releases: `dotnet run -c Release -- ../sql ../results 10000`.

Forsøg 6 (H3, sen afvisning af en afsluttet release) køres for sig og skriver `results/overwrite.md`: `dotnet run -c Release -- ../sql ../results overwrite`.

Ryd op med `docker compose down -v`. Databaserne er adskilt fra applikationens.

## Forbehold

- Svartider måles i klienten og indeholder driver og netværk til Docker, ca. 1 ms. Brug planerne til at sammenligne arbejdet i databasen.
- Data er syntetiske og ligger i hukommelsen. Forholdet mellem tallene er resultatet, ikke tallene selv.
- Forsøg 3: PostgreSQL afbrydes af klienten mellem to skrivninger. Ét `updateOne` har intet "mellem", så her fejler serveren på en ugyldig del af opdateringen.
- Skrivehastighed sammenlignes ikke, fordi standardindstillingerne for durability er forskellige.
