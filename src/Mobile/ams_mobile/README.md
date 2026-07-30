# AMS — Physical Verification (Flutter)

The mobile half of Module 14. An auditor walks a site, scans an asset tag, records what
they found, and moves on. Everything else is arranged around not interrupting that.

Specifications: `docs/AssetManagement_Modules.md` Module 14, `docs/ARCHITECTURE.md` §4
(MFA) and §7 (time), `docs/schema/AssetManagement_Schema_v2.sql`
(`PhysicalVerificationCycles`, `PhysicalVerifications`).

## The flow

1. **Sign in** — `POST /api/identity/login`. When the account has a second factor the
   server answers **200** with `mfaRequired: true` and a `challengeToken`; the app then
   posts that token and the code to `POST /api/identity/mfa/verify`. The 200 matters: the
   credentials *were* accepted, and a client that treats anything without a token as
   failure locks out every enrolled user.
2. **Scan** — resolved against the cycle roster held on the device. No round trip.
3. **Capture** — condition, GPS, photo, serial check, remark.
4. **Save** — written to SQLite first, then sent. The queue drains itself when
   connectivity returns.

## Five decisions worth knowing

**The raw scan is sent, not just the asset it resolved to.** `ScannedQrValue` travels
verbatim and the server sets `HasQrMismatch` itself. A mismatch is a finding — a
duplicated sticker, a label moved between machines, a re-tag that never reached the
register — and the app surfaces it at capture time so the auditor knows while they are
still standing there. The capture is **not** blocked: when a scan matches nothing in the
cycle at all, the app offers the roster to pick from and sends the scan anyway. Refusing
would throw away the observation along with the problem.

**Scans resolve against `QrCodeValue`, then `AssetNumber`.** They are separate columns and
the QR value is frequently a GUID, so matching on the asset number alone would flag every
correctly-labelled asset as mismatched — turning the one signal physical verification
exists to produce into noise. The fallback to the asset number applies only where no tag
has been issued. This is deliberately the same rule the server applies, so the device and
the server reach the same judgement rather than diverging.

**Scans resolve offline.** The cycle roster from `GET /api/verification/assets` is cached
in SQLite and matched locally. Asking the server to identify every scan would put the one
unavoidable network call in the middle of the flow, in exactly the stock rooms and plant
rooms where verification happens and coverage does not.

**Coordinates are strings, end to end.** `GpsLatitude` and `GpsLongitude` are
`DECIMAL(9,6)`. The fix is rounded once, in `LocationService`, and carried as text through
SQLite and into the JSON body — the API's web defaults include `AllowReadingFromString`,
so a quoted decimal binds exactly and the value never passes through a JavaScript double.
The reading is anti-fraud evidence; the digits the auditor saw are the digits that get
stored.

**A duplicate 409 at sync is an outcome, not an error.** The unique index on
(cycle, asset) allows one verification per asset per cycle. When the server rejects a
queued capture for that reason, the app marks it *already verified*, reads the roster to
show what was recorded and when, and never retries. A queue that retries a permanent
conflict never empties, and a badge that never clears is one the auditor stops reading.
The endpoint's *other* 409 — the cycle is not open — is treated as a refusal instead.

## Offline

Captures are saved to SQLite and are considered recorded at that moment; the network is a
background detail from then on. `ConnectivityService` announces the transition back
online and the queue drains oldest-first, stopping at the first capture that still cannot
reach the server — an auditor in a dead spot should not also get a flat battery.

`PendingCapture` carries a client-generated `clientCaptureId`. The unique index cannot
cover the case where a post committed on the server and the response was lost on the way
back; without the idempotency key that retry is indistinguishable from a real duplicate.

Sign-out deliberately leaves the queue in place. It is the auditor's unsynced work, and
discarding it on a mis-tap loses a day of walking.

## Layout

```
lib/
  core/           api client, auth + token store, sqflite, connectivity, camera + GPS
  features/
    auth/         sign-in and the MFA challenge
    verification/ domain, data (API + DAO), application (controller), presentation
  shared/         theme and the reusable widgets
```

## Configuration

The API base address is compile-time, not a settings screen — a field that lets someone
retype the server address is a phishing surface.

```bash
flutter run       --dart-define=AMS_API_BASE_URL=http://localhost:1600
flutter build apk --dart-define=AMS_API_BASE_URL=https://ams.example.com
```

The default is `http://localhost:1600` (ARCHITECTURE §1). Cleartext HTTP is enabled in
`android/app/src/debug/AndroidManifest.xml` **only**, so a release build cannot quietly
accept plain HTTP for a token and site photographs.

## Server endpoints this app expects

| Method | Path | Purpose |
|---|---|---|
| POST | `/api/identity/login` | Credentials → token, or an MFA challenge |
| POST | `/api/identity/mfa/verify` | Challenge token + code → token |
| GET | `/api/verification/cycle` | Active cycle and progress |
| GET | `/api/verification/assets` | The roster cached for offline scanning |
| POST | `/api/verification` | Record one verification; 409 on the unique index |

All five exist. Two details of the record payload are dictated by how the API
deserializes rather than by taste, and both are pinned by tests:

- `condition` is sent as the **name** (`"Good"`, `"Repair"`, `"Scrap"`, `"Missing"`). The
  API registers a `JsonStringEnumConverter`, and the same spelling is what the column
  holds, so a condition has one representation rather than two. Inserting a member into
  the server's enum would shift every ordinal after it and nothing would fail — the app
  would keep sending the same number and the server would keep accepting it, now meaning
  something else. A name either matches or is rejected.
- `gpsLatitude` / `gpsLongitude` are sent as **strings**, which bind to `decimal?` via
  `AllowReadingFromString`.

`GET /api/verification/assets` returns `qrCodeValue` on each row so the device can resolve
a scan the way the server judges it. The app tolerates the field being absent and falls
back to the asset number, but the fallback is a degradation: a GUID tag would then miss
locally and send the auditor to the manual picker for a correctly-labelled asset.

### Known gap

There is no photo **upload** endpoint. `RecordVerificationRequest.PhotoPath` is a string,
so the app sends the device-local path and keeps the file until the capture is cleared
from the queue. Photographs therefore do not reach the server yet. Closing this needs a
multipart or blob endpoint on the Verification module; the app already captures, stores
and tracks the file.

## Checks

```bash
flutter analyze          # clean
flutter test             # domain rules: QR mismatch, condition values, GPS precision
flutter build apk --debug
```
