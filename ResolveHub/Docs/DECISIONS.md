# DECISIONS.md — Resolve Hub Architecture Decision Log

Every meaningful architectural or technical decision made during the building of
this project is recorded here, along with the rationale.

---

## D-001 · Password Hashing: PBKDF2 / HMAC-SHA256

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Core/Security/SecureHasher.cs`                        |

### Decision
Use `Rfc2898DeriveBytes.Pbkdf2` with HMAC-SHA256, 100,000 iterations, and a
16-byte cryptographically secure random salt (`RandomNumberGenerator.GetBytes`).
Store passwords as `base64(salt):base64(hash)` in the SQLite `Users.PasswordHash` column.

### Rationale
- **PBKDF2 is built into .NET** — no external dependency, unlike BCrypt or Argon2.
- **100,000 iterations** meets the NIST SP 800-132 recommendation for 2025+.
- **`CryptographicOperations.FixedTimeEquals`** prevents timing-based brute-force.
- **Never BCrypt** — BCrypt truncates passwords at 72 bytes; PBKDF2 does not.

---

## D-002 · Database: Microsoft.Data.Sqlite (raw SQL, no ORM)

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Data/DatabaseService.cs`, `ResolveHub.csproj`         |

### Decision
Use `Microsoft.Data.Sqlite` 8.0.10 with hand-written, parameterised SQL queries.
No Entity Framework Core, Dapper, or other ORM.

### Rationale
- **Educational clarity** — raw SQL keeps the data layer transparent for students
  learning the stack.
- **Minimal footprint** — the app targets a single local machine; ORM overhead is
  unjustified.
- **Parameterised queries everywhere** — prevents SQL injection.
- **Microsoft.Data.Sqlite** is the official Microsoft package; chosen over
  `System.Data.SQLite` (community) for better .NET 8 integration.

---

## D-003 · Database file location: `AppData\Roaming\ResolveHub\`

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Config/AppSettings.cs`, `Data/DatabaseService.cs`     |

### Decision
The SQLite database file is written to
`%APPDATA%\ResolveHub\resolvehub.db` (resolved at runtime via
`Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)`).

### Rationale
- **Never in the project folder** — prevents the DB from being accidentally
  committed to Git (a common security leak with SQLite).
- **`AppData\Roaming`** is the Windows-standard location for per-user application
  data.
- A `.gitignore` entry for `*.db` is also added as a defence-in-depth measure.

---

## D-004 · Custom Hash Table (separate chaining, 1 000 buckets)

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Core/DataStructures/ComplaintHashTable.cs`            |

### Decision
Implement a custom hash table instead of `Dictionary<string, Complaint>`.
Use separate chaining (linked-list per bucket) with an initial capacity of 1 000.

### Rationale
- **DSA requirement** — the spec explicitly requires a custom hash table.
- **Separate chaining** was preferred over open addressing because it degrades
  gracefully under high load and never needs rehashing for this dataset size.
- **Composite key format** `category:hostel:room` covers all meaningful axes
  of deduplication with a single lookup.

---

## D-005 · Binary Max-Heap Priority Queue (dynamic array-backed)

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Core/DataStructures/ComplaintMaxHeap.cs`              |

### Decision
Implement a binary max-heap backed by a `List<Complaint>` (zero-index root).
Priority formula: `(Urgency × 10) + (HoursPending × 1.5) + (DuplicateCount × 5)`.

### Rationale
- **O(log n) insert and extract** vs O(n) for a sorted list under insertions.
- **`List<T>` backing** gives dynamic resizing without a fixed array.
- **Rebuild on duplicate merge** — when DuplicateCount changes, a full O(n) rebuild
  is triggered. This is acceptable because duplicates are rare events.
- **Priority formula** was designed so that both age and breadth (duplicates)
  influence urgency, incentivising quick resolution.

---

## D-006 · Prefix Trie for Auto-Complete

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Core/DataStructures/CategoryTrie.cs`                  |

### Decision
Implement a standard prefix trie with `Dictionary<char, TrieNode>` children
(supports full Unicode, not just ASCII).

### Rationale
- **O(m) prefix search** where m = query length, independent of vocabulary size.
- **Dictionary children** instead of a fixed `char[26]` array — handles
  categories with spaces, hyphens, and digits (e.g. "room maintenance", "other").

---

## D-011 · Category Standardization & UI Navigation Fix

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-11-14                                             |
| **Status**  | Accepted                                               |
| **Files**   | `StudentDashboardForm.cs`, `ComplaintEngine.cs`       |

### Decision
1. Replaced the "Wi-Fi" complaint category with "Other" in the `Categories` array and pre-seeded `CategoryTrie` so students can submit grievances beyond standard categories.
2. Initialised bounds directly during sidebar nav button creation in `AddNavItem` instead of relying exclusively on asynchronous resize events, resolving initial text and icon clipping.

### Rationale
- Allows general complaints that fall outside plumbing, electricity, etc.
- Prevents visual layout bugs on high-DPI or immediate first paints.

---

## D-007 · TCP Socket: loopback-only, 127.0.0.1:5000

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Network/LocalTcpServer.cs`, `Network/LocalTcpClient.cs` |

### Decision
Bind the TCP server **exclusively to `IPAddress.Loopback` (127.0.0.1)**, not to
`IPAddress.Any` (0.0.0.0).

### Rationale
- **Security** — binding to `127.0.0.1` makes the socket unreachable from the
  LAN or internet; only processes on the same machine can connect.
- **No auth required** — a local attacker with process-level access already has
  higher privileges than the socket grants.
- **Raw TCP** was chosen over SignalR/gRPC because the spec explicitly requires
  socket implementation and the application is single-machine.

---

## D-008 · Configuration: No Hard-Coded Secrets

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `Config/AppSettings.cs`                                |

### Decision
All configuration lives in `AppSettings.cs`. No API keys, passwords, or connection
strings appear in source code. The database path is derived at runtime.

### Rationale
- **Zero hard-coded secrets** — there are no external API keys in this milestone.
  If they are added later, they must come from environment variables or an
  encrypted user-secrets store, never from source code.
- **Single point of change** — brand colours, ports, and paths are constants in
  one class.

---

## D-009 · UI: Programmatic WinForms (no Designer)

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-10-27                                             |
| **Status**  | Accepted                                               |
| **Files**   | `UI/Forms/*.cs`                                        |

### Decision
All UI is built in code (`InitializeComponent` method), not with the Visual
Studio Designer (`.Designer.cs` files).

### Rationale
- **Version control friendly** — Designer files generate brittle, hard-to-diff XML.
- **Theme system** — `AppTheme.cs` factory methods ensure every control is styled
  consistently; Designer-built forms scatter style values everywhere.
- **`TableLayoutPanel` + percentage columns** — ensures the layout scales cleanly
  across different screen resolutions.

---

## D-010 · Removal of Seeded Demo Data & Institution Email Domain

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-11-18                                             |
| **Status**  | Superceded / Updated                                   |
| **Files**   | `Data/DatabaseService.cs`, `UI/Forms/RegisterForm.cs`   |

### Decision
Removed initial demo student and complaint auto-seeding. Registration now strictly enforces the official institutional email domain (`@uet.edu.pk`).

### Rationale
- Production readiness and realistic demonstration of the sign-up workflow.
- Ensures all registered accounts are valid university members.

---

## D-012 · Persistent Storage, Image Attachments & Enhanced Deduplication

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-11-18                                             |
| **Status**  | Accepted                                               |
| **Files**   | `DatabaseService.cs`, `StudentDashboardForm.cs`, `Complaint.cs` |

### Decision
1. Complaints are stored permanently in SQLite, and hydrated into `ComplaintEngine` on application startup.
2. Cross-room deduplication within the same hostel via `CompositeKey = "{Category}:{HostelName}"`.
3. Per-student prevention of submitting identical complaint categories for the same hostel.
4. In-app logout feature returning the session directly to `LoginForm`.

---

## D-013 · Dual Image Storage (SQLite BLOB + Filesystem) & Binary Magic Byte Security

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-11-28                                             |
| **Status**  | Accepted                                               |
| **Files**   | `DatabaseService.cs`, `StudentDashboardForm.cs`, `Complaint.cs` |

### Decision
1. Binary magic byte inspection (`IsValidPngOrJpg`) validates the genuine file signature (PNG: `89 50 4E 47`, JPG: `FF D8 FF`) to prevent malicious or disguised file uploads.
2. Image binary bytes are saved directly into the SQLite database as an `ImageData BLOB` column, while also keeping a copy in `%APPDATA%\ResolveHub\Uploads` with a unique GUID filename.
3. Added an in-app image viewer dialog in the complaints table so users can inspect attached evidence directly.
4. Thread-synchronized `DatabaseService` using an internal lock and connection state check to prevent concurrency exceptions.


---

## D-014 · Single-Hostel Scope, Year-Prefixed Student Email & Merged Complaint Log

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-12-02                                             |
| **Status**  | Accepted                                               |
| **Files**   | `AppSettings.cs`, `RegisterForm.cs`, `DatabaseService.cs`, `StudentDashboardForm.cs`, `LoginForm.cs` |

### Decision
1. Locked the application to a single hostel (`AppSettings.HostelName = "Hostel A"`).
2. Student registration emails must start with a 4-digit admission year followed by identifier characters and end with `@uet.edu.pk` (e.g., `2024cs042@uet.edu.pk`). Students admitted more than 5 years ago (`DateTime.Now.Year - year > 5`) or with future years are rejected.
3. Added a `ComplaintSupporters` SQLite table so when a student's complaint merges with an existing complaint, the student is linked to that complaint and immediately sees it in their Dashboard and My Complaints log (persisting across logout/login).
4. Fixed `StudentDashboardForm` initialisation order (`LoadComplaints()` before `InitializeComponent()`) so stats and logs render immediately upon login.
5. Preserved window state/size across `LoginForm` and dashboard forms during login and sign-out, and elevated the `Sign Out` button into its own sidebar footer row.

---

## D-015 · Floor Incharge Dashboard & Archive of RT Features

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-12-05                                             |
| **Status**  | Superseded by D-016 (RT restored)                      |
| **Files**   | `FloorInchargeDashboardForm.cs`, `RegisterForm.cs`, `LoginForm.cs`, `DatabaseService.cs` |

### Decision
1. Temporarily archived Resident Tutor (RT) features until the RT milestone was scheduled.
2. Implemented `FloorInchargeDashboardForm` as the active second role (`UserRole.FloorIncharge`), routed from `LoginForm`.
3. Added Floor Incharge registration directly in `RegisterForm.cs` with floor assignment (`Floor 1`, `Floor 2`, `Floor 3`), strictly enforcing a maximum of 3 Floor Incharges (1 per floor) in both the UI and `DatabaseService.CreateUser`.
4. Exposed `ComplaintMaxHeap` priority ordering (`GetAllByPriority`, `PeekHighestPriority`) and `CategoryTrie` search suggestions (`Suggest`) inside `FloorInchargeDashboardForm` alongside status updates and image inspection.

---

## D-016 · Resident Tutor (RT) Dashboard, Remarks Audit Trail & Complaint Assignment

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-12-12                                             |
| **Status**  | Accepted                                               |
| **Files**   | `RtDashboardForm.cs`, `ComplaintRemark.cs`, `Complaint.cs`, `User.cs`, `AppSettings.cs`, `DatabaseService.cs`, `LoginForm.cs`, `RegisterForm.cs` |

### Decision
1. Implemented `RtDashboardForm` as the third role (`UserRole.ResidentTutor = 2`), enforcing `AppSettings.MaxResidentTutors = 1` per hostel in both `RegisterForm` and `DatabaseService.CreateUser`.
2. Added `AssignedToId` and `AssignedToName` columns on `Complaints` plus a `ComplaintRemarks` table (`ComplaintRemark` model) to track every assignment and status update with author name, role, status snapshot, and UTC timestamp.
3. Added `StudentSummary` aggregation (`GetStudentsForHostelComplaints`), profile editing with synced author/assignee names (`UpdateUserProfile`), emergency complaint alerting, and complaint history review inside `RtDashboardForm`.

---

## D-017 · Senior Warden Dashboard, Delegation, Escalation, Staff Supervision & Analytics

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-12-21                                             |
| **Status**  | Accepted                                               |
| **Files**   | `SeniorWardenDashboardForm.cs`, `AppSettings.cs`, `User.cs`, `ComplaintRemark.cs`, `DatabaseService.cs`, `LoginForm.cs`, `RegisterForm.cs` |

### Decision
1. Added `UserRole.SeniorWarden = 3` as the top hostel supervisory role, strictly capped at `AppSettings.MaxSeniorWardens = 1` per hostel in both `RegisterForm` and `DatabaseService.CreateUser`, and routed from `LoginForm`.
2. Added an SLA threshold constant (`AppSettings.OverdueThresholdHours = 48`) to flag overdue open complaints alongside Critical emergencies in a dedicated **Emergencies & SLA** view.
3. Extended `DatabaseService` with:
   - Delegation overload on `AssignComplaintToUser` so the delegator (Senior Warden) is recorded as the audit remark author when assigning/reassigning complaints to a Floor Incharge, Resident Tutor, or self, with an optional directive note.
   - `UpdateComplaintUrgency` to escalate or adjust complaint severity inside a transaction while logging the previous/new urgency level to `ComplaintRemarks` and rebuilding the in-memory `ComplaintMaxHeap`.
   - `GetStaffWorkloadSummaries`, `GetAllStaffForHostel`, and `SetUserActiveStatus` (enforcing `MaxFloorIncharges`, `MaxResidentTutors`, `MaxSeniorWardens`, and one-active-incharge-per-floor constraints when reactivating staff accounts).
   - `GetAllStudentsInHostel` (`LEFT JOIN` against `Complaints` and `ComplaintSupporters`) so the Senior Warden sees every active student in the hostel, including those with zero complaints.
4. Built `SeniorWardenDashboardForm` with 8 executive views: **Overview**, **All Complaints** (with `CategoryTrie` search auto-complete, floor/status/urgency/assignee filters, delegation, urgency escalation, and CSV export), **Emergencies & SLA**, **Staff Supervision**, **Analytics** (custom GDI+ horizontal bar charts with zero external packages + full executive CSV report export), **Students** directory, **Audit & History** (unified `ComplaintRemarks` trail + closed complaints archive), and **Profile**.

---

## D-018 · Admin Control Center, Full User Lifecycle, Network Diagnostics & DB Maintenance

| Field       | Value                                                  |
|-------------|--------------------------------------------------------|
| **Date**    | 2026-12-26                                             |
| **Status**  | Accepted                                               |
| **Files**   | `AdminDashboardForm.cs`, `AdminModels.cs`, `AppSettings.cs`, `User.cs`, `DatabaseService.cs`, `LoginForm.cs`, `RegisterForm.cs` |

### Decision
1. Added `UserRole.Admin = 4` as the top-level system administrator role, strictly capped at `AppSettings.MaxAdmins = 1` in both `RegisterForm` and `DatabaseService.CreateUser` (with last-active-Admin deactivation protection in `SetUserActiveStatus`), and routed from `LoginForm`.
2. Added `Core/Models/AdminModels.cs` containing `SystemAuditLog`, `NetworkDevice`, and `DatabaseStats`.
3. Extended `DatabaseService` with two new SQLite tables:
   - `SystemAuditLogs` to persistently record privileged Admin actions (user creation/edit, password reset, activation toggles, complaint deletion, DB backup/vacuum, upload cleanup, exports, and device management).
   - `NetworkDevices` to store hostel access point/router IP addresses with last ping latency, packet loss percentage, status, and timestamp (supporting the project PDF's Network Issues ping diagnostic requirement).
4. Added Admin-specific data operations: `GetAllUsers`, `AdminUpdateUser` (syncing names across `Complaints` and `ComplaintRemarks`), `GetAllAuthoritySummaries`, `DeleteComplaint` (transactional cascading delete), `GetDatabaseStats`, `BackupDatabase` (`VACUUM INTO`), `OptimizeDatabase` (`PRAGMA optimize; VACUUM;`), and orphaned upload detection/cleanup.
5. Built `AdminDashboardForm` following the exact `SeniorWardenDashboardForm` layout and `AppTheme` pattern with 8 views: **Overview**, **User Management**, **All Complaints** (with Admin delete), **Network & Server** (live `LocalTcpClient` PING/STATUS probe + ICMP `Ping` diagnostics), **System Analytics**, **Database & Storage**, **Audit & History**, and **Profile**.
