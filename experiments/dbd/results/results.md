
## 10000 releases

Entries: 49254. Times are median / p95, measured in the client.

| Experiment | PostgreSQL | MongoDB |
|---|---|---|
| 1 queue, no index | 2.48 / 3.13 ms (n=455) | 6.07 / 7.34 ms (n=455) |
| 1 queue, index | 1.53 / 2.19 ms (n=1000) | 1.67 / 2.30 ms (n=1000) |
| 2 history | 0.98 / 1.87 ms (n=1000) | 1.04 / 2.01 ms (n=1000) |
| 5 rejections per field | 7.39 / 8.49 ms (n=30) | 68.70 / 85.07 ms (n=30) |

Same answers: queue=True, history=True, rejections=True (ean 9833 title 5889 version 3842)

### 3 failure during a review

| Variant | State afterwards | Consistent |
|---|---|---|
| PostgreSQL, one transaction | AwaitingQc, pending 3, events 0 (Client failed between two writes) | True |
| PostgreSQL, separate statements | AwaitingQc, pending 0, events 0 (Client failed between two writes) | False |
| MongoDB, one updateOne | AwaitingQc, pending 3, events 0 (The field 'submittedAt' must be an array but is of type date in document {_id: UUID("61dbea7e-f9e5-4c20-0ac5-b4df37db076f")}) | True |
| MongoDB, two updateOne | AwaitingQc, pending 0, events 0 (Client failed between two writes) | False |

### 4 two simultaneous reviews (approve and reject)

| Database | Releases | Exactly one winner | Consistent |
|---|---|---|---|
| PostgreSQL | 200 | 200 | 200 |
| MongoDB | 200 | 200 | 200 |

## 100000 releases

Entries: 493112. Times are median / p95, measured in the client.

| Experiment | PostgreSQL | MongoDB |
|---|---|---|
| 1 queue, no index | 10.23 / 17.04 ms (n=67) | 43.94 / 63.35 ms (n=67) |
| 1 queue, index | 1.54 / 2.32 ms (n=1000) | 1.66 / 2.35 ms (n=1000) |
| 2 history | 1.04 / 2.04 ms (n=1000) | 1.10 / 2.11 ms (n=1000) |
| 5 rejections per field | 33.82 / 42.07 ms (n=30) | 743.32 / 1060.23 ms (n=30) |

Same answers: queue=True, history=True, rejections=True (ean 97836 title 58576 version 39751)
