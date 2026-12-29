using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ResolveHub.Core.Models;
using ResolveHub.Config;
using ResolveHub.Network;

namespace ResolveHub.Data
{
    public class DatabaseService : IDisposable
    {
        private SqliteConnection? _connection;
        private readonly string _dbPath;
        private readonly object _lock = new();
        private bool _disposed;
        private bool _localInitialized;
        private bool _isRemoteMode;
        private string _remoteHost = AppSettings.TcpHost;
        private int _remotePort = AppSettings.TcpPort;

        public bool IsRemoteMode => _isRemoteMode;
        public string RemoteHost => _remoteHost;
        public int RemotePort    => _remotePort;

        public DatabaseService(string? dbPath = null)
        {
            _dbPath = dbPath ?? AppSettings.DatabasePath;
            EnsureLocalDbInitialized();
        }

        private DatabaseService(string remoteHost, int remotePort, bool isRemote)
        {
            _dbPath       = AppSettings.DatabasePath;
            _isRemoteMode = isRemote;
            _remoteHost   = string.IsNullOrWhiteSpace(remoteHost) ? AppSettings.TcpHost : remoteHost.Trim();
            _remotePort   = remotePort is > 0 and <= 65535 ? remotePort : AppSettings.TcpPort;
        }

        public static DatabaseService CreateRemote(string host, int port)
        {
            var svc = new DatabaseService(host, port, true);
            AppSettings.ServerHost         = svc._remoteHost;
            AppSettings.ServerPort         = svc._remotePort;
            AppSettings.IsRemoteClientMode = true;
            return svc;
        }

        public void EnableRemoteClient(string host, int port)
        {
            _remoteHost   = string.IsNullOrWhiteSpace(host) ? AppSettings.TcpHost : host.Trim();
            _remotePort   = port is > 0 and <= 65535 ? port : AppSettings.TcpPort;
            _isRemoteMode = true;
            AppSettings.ServerHost         = _remoteHost;
            AppSettings.ServerPort         = _remotePort;
            AppSettings.IsRemoteClientMode = true;
        }

        public void EnableLocalMode()
        {
            _isRemoteMode = false;
            AppSettings.ServerHost         = AppSettings.TcpHost;
            AppSettings.ServerPort         = AppSettings.TcpPort;
            AppSettings.IsRemoteClientMode = false;
            EnsureLocalDbInitialized();
        }

        private void EnsureLocalDbInitialized()
        {
            if (_localInitialized) return;
            lock (_lock)
            {
                if (_localInitialized) return;
                Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
                Directory.CreateDirectory(AppSettings.UploadsDirectory);

                string connectionString = new SqliteConnectionStringBuilder
                {
                    DataSource = _dbPath,
                    Mode       = SqliteOpenMode.ReadWriteCreate,
                    Cache      = SqliteCacheMode.Shared
                }.ToString();

                _connection = new SqliteConnection(connectionString);
                _connection.Open();
                _localInitialized = true;
            }
            RunMigrations();
        }

        private void EnsureConnectionOpen()
        {
            EnsureLocalDbInitialized();
            if (_connection!.State != System.Data.ConnectionState.Open)
            {
                _connection.Open();
            }
        }

        private T RemoteCall<T>(string method, params object?[] args)
        {
            var jsonArgs = new JsonElement[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                string raw = JsonSerializer.Serialize(args[i], LocalTcpClient.JsonOptions);
                jsonArgs[i] = JsonDocument.Parse(raw).RootElement;
            }

            var resp = LocalTcpClient.Send(_remoteHost, _remotePort, "DB_CALL", new
            {
                Method = method,
                Args   = jsonArgs
            });

            if (!resp.Success)
                throw new InvalidOperationException(resp.Message);

            if (!resp.Data.HasValue || resp.Data.Value.ValueKind == JsonValueKind.Null)
                return default!;

            return resp.Data.Value.Deserialize<T>(LocalTcpClient.JsonOptions)!;
        }

        private void RemoteCallVoid(string method, params object?[] args)
        {
            RemoteCall<object?>(method, args);
        }

        private void RunMigrations()
        {
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(@"
                    PRAGMA journal_mode = WAL;
                    PRAGMA foreign_keys = ON;

                    CREATE TABLE IF NOT EXISTS Users (
                        Id           INTEGER PRIMARY KEY AUTOINCREMENT,
                        FullName     TEXT    NOT NULL,
                        Email        TEXT    NOT NULL UNIQUE,
                        StudentId    TEXT    NOT NULL UNIQUE,
                        PasswordHash TEXT    NOT NULL,
                        HostelName   TEXT    NOT NULL DEFAULT '',
                        RoomNumber   TEXT    NOT NULL DEFAULT '',
                        Role         INTEGER NOT NULL DEFAULT 0,
                        CreatedAt    TEXT    NOT NULL DEFAULT (datetime('now')),
                        IsActive     INTEGER NOT NULL DEFAULT 1
                    );

                    CREATE TABLE IF NOT EXISTS Complaints (
                        Id              INTEGER PRIMARY KEY AUTOINCREMENT,
                        ComplaintNumber TEXT    NOT NULL UNIQUE,
                        Title           TEXT    NOT NULL,
                        Description     TEXT    NOT NULL DEFAULT '',
                        Category        TEXT    NOT NULL,
                        HostelName      TEXT    NOT NULL,
                        FloorName       TEXT    NOT NULL DEFAULT '',
                        RoomNumber      TEXT    NOT NULL,
                        Urgency         INTEGER NOT NULL DEFAULT 2,
                        DuplicateCount  INTEGER NOT NULL DEFAULT 0,
                        Status          INTEGER NOT NULL DEFAULT 0,
                        StudentId       INTEGER NOT NULL REFERENCES Users(Id),
                        StudentName     TEXT    NOT NULL DEFAULT '',
                        AssignedToId    INTEGER REFERENCES Users(Id),
                        AssignedToName  TEXT    NOT NULL DEFAULT '',
                        ImagePath       TEXT,
                        ImageData       BLOB,
                        CreatedAt       TEXT    NOT NULL DEFAULT (datetime('now')),
                        UpdatedAt       TEXT
                    );

                    CREATE TABLE IF NOT EXISTS ComplaintSupporters (
                        ComplaintId INTEGER NOT NULL REFERENCES Complaints(Id) ON DELETE CASCADE,
                        StudentId   INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
                        JoinedAt    TEXT    NOT NULL DEFAULT (datetime('now')),
                        PRIMARY KEY (ComplaintId, StudentId)
                    );

                    CREATE TABLE IF NOT EXISTS ComplaintRemarks (
                        Id             INTEGER PRIMARY KEY AUTOINCREMENT,
                        ComplaintId    INTEGER NOT NULL REFERENCES Complaints(Id) ON DELETE CASCADE,
                        AuthorId       INTEGER NOT NULL REFERENCES Users(Id),
                        AuthorName     TEXT    NOT NULL DEFAULT '',
                        AuthorRole     TEXT    NOT NULL DEFAULT '',
                        Remark         TEXT    NOT NULL,
                        StatusSnapshot INTEGER,
                        CreatedAt      TEXT    NOT NULL DEFAULT (datetime('now'))
                    );

                    CREATE TABLE IF NOT EXISTS SystemAuditLogs (
                        Id         INTEGER PRIMARY KEY AUTOINCREMENT,
                        ActorId    INTEGER,
                        ActorName  TEXT    NOT NULL DEFAULT '',
                        ActorRole  TEXT    NOT NULL DEFAULT '',
                        Action     TEXT    NOT NULL,
                        Target     TEXT    NOT NULL DEFAULT '',
                        Details    TEXT    NOT NULL DEFAULT '',
                        CreatedAt  TEXT    NOT NULL DEFAULT (datetime('now'))
                    );

                    CREATE TABLE IF NOT EXISTS NetworkDevices (
                        Id            INTEGER PRIMARY KEY AUTOINCREMENT,
                        HostelName    TEXT    NOT NULL,
                        FloorName     TEXT    NOT NULL,
                        DeviceLabel   TEXT    NOT NULL,
                        IpAddress     TEXT    NOT NULL,
                        LastLatencyMs REAL,
                        LastLossPct   INTEGER,
                        LastStatus    TEXT    NOT NULL DEFAULT 'Untested',
                        LastCheckedAt TEXT
                    );

                    CREATE INDEX IF NOT EXISTS idx_complaints_student ON Complaints(StudentId);
                    CREATE INDEX IF NOT EXISTS idx_complaints_status  ON Complaints(Status);
                    CREATE INDEX IF NOT EXISTS idx_remarks_complaint  ON ComplaintRemarks(ComplaintId);
                    CREATE INDEX IF NOT EXISTS idx_audit_created      ON SystemAuditLogs(CreatedAt);
                ");

                TryAddColumn("ALTER TABLE Complaints ADD COLUMN ImageData BLOB;");
                TryAddColumn("ALTER TABLE Complaints ADD COLUMN AssignedToId INTEGER REFERENCES Users(Id);");
                TryAddColumn("ALTER TABLE Complaints ADD COLUMN AssignedToName TEXT NOT NULL DEFAULT '';");
            }
        }

        private void TryAddColumn(string alterSql)
        {
            try
            {
                ExecuteNonQuery(alterSql);
            }
            catch
            {
            }
        }

        public int CreateUser(User user)
        {
            if (_isRemoteMode) return RemoteCall<int>(nameof(CreateUser), user);
            lock (_lock)
            {
                EnsureConnectionOpen();

                if (user.Role == UserRole.FloorIncharge)
                {
                    int current = GetUserCountByRoleInternal(UserRole.FloorIncharge);
                    if (current >= AppSettings.MaxFloorIncharges)
                        throw new InvalidOperationException($"Maximum limit of {AppSettings.MaxFloorIncharges} Floor Incharges has been reached.");
                }
                else if (user.Role == UserRole.ResidentTutor)
                {
                    int current = GetUserCountByRoleInternal(UserRole.ResidentTutor);
                    if (current >= AppSettings.MaxResidentTutors)
                        throw new InvalidOperationException($"Maximum limit of {AppSettings.MaxResidentTutors} Resident Tutor(s) has been reached.");
                }
                else if (user.Role == UserRole.SeniorWarden)
                {
                    int current = GetUserCountByRoleInternal(UserRole.SeniorWarden);
                    if (current >= AppSettings.MaxSeniorWardens)
                        throw new InvalidOperationException($"Maximum limit of {AppSettings.MaxSeniorWardens} Senior Warden(s) has been reached.");
                }
                else if (user.Role == UserRole.Admin)
                {
                    int current = GetUserCountByRoleInternal(UserRole.Admin);
                    if (current >= AppSettings.MaxAdmins)
                        throw new InvalidOperationException($"Maximum limit of {AppSettings.MaxAdmins} Admin account(s) has been reached.");
                }

                ExecuteNonQuery(@"
                    INSERT INTO Users (FullName, Email, StudentId, PasswordHash, HostelName, RoomNumber, Role)
                    VALUES (@name, @email, @sid, @hash, @hostel, @room, @role);",
                    new SqliteParameter("@name",   user.FullName),
                    new SqliteParameter("@email",  user.Email),
                    new SqliteParameter("@sid",    user.StudentId),
                    new SqliteParameter("@hash",   user.PasswordHash),
                    new SqliteParameter("@hostel", user.HostelName),
                    new SqliteParameter("@room",   user.RoomNumber),
                    new SqliteParameter("@role",   (int)user.Role));

                return (int)(long)(ExecuteScalar("SELECT last_insert_rowid();") ?? 0L);
            }
        }

        public User? FindUserByEmail(string email)
        {
            if (_isRemoteMode) return RemoteCall<User?>(nameof(FindUserByEmail), email);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(
                    "SELECT * FROM Users WHERE Email = @email AND IsActive = 1;",
                    new SqliteParameter("@email", email));

                using var reader = cmd.ExecuteReader();
                return reader.Read() ? MapUser(reader) : null;
            }
        }

        public bool EmailExists(string email)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(EmailExists), email);
            lock (_lock)
            {
                EnsureConnectionOpen();
                long count = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE Email = @email;",
                    new SqliteParameter("@email", email)) ?? 0L);
                return count > 0;
            }
        }

        public bool StudentIdExists(string studentId)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(StudentIdExists), studentId);
            lock (_lock)
            {
                EnsureConnectionOpen();
                long count = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE StudentId = @sid;",
                    new SqliteParameter("@sid", studentId)) ?? 0L);
                return count > 0;
            }
        }

        public int GetUserCountByRole(UserRole role)
        {
            if (_isRemoteMode) return RemoteCall<int>(nameof(GetUserCountByRole), role);
            lock (_lock)
            {
                EnsureConnectionOpen();
                return GetUserCountByRoleInternal(role);
            }
        }

        private int GetUserCountByRoleInternal(UserRole role)
        {
            long count = (long)(ExecuteScalar(
                "SELECT COUNT(*) FROM Users WHERE Role = @role AND IsActive = 1;",
                new SqliteParameter("@role", (int)role)) ?? 0L);
            return (int)count;
        }

        public int GetFloorInchargeCount() => GetUserCountByRole(UserRole.FloorIncharge);

        public int GetResidentTutorCount() => GetUserCountByRole(UserRole.ResidentTutor);

        public int GetSeniorWardenCount() => GetUserCountByRole(UserRole.SeniorWarden);

        public int GetAdminCount() => GetUserCountByRole(UserRole.Admin);

        public bool HostelHasActiveAdmin(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(HostelHasActiveAdmin), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                long count = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE Role = @role AND IsActive = 1 AND LOWER(HostelName) = LOWER(@hostel);",
                    new SqliteParameter("@role", (int)UserRole.Admin),
                    new SqliteParameter("@hostel", hostelName)) ?? 0L);
                return count > 0;
            }
        }

        public List<User> GetAllUsers(bool includeInactive = true)
        {
            if (_isRemoteMode) return RemoteCall<List<User>>(nameof(GetAllUsers), includeInactive);
            lock (_lock)
            {
                EnsureConnectionOpen();
                string sql = includeInactive
                    ? "SELECT * FROM Users ORDER BY Role DESC, IsActive DESC, FullName ASC;"
                    : "SELECT * FROM Users WHERE IsActive = 1 ORDER BY Role DESC, FullName ASC;";

                using var cmd = CreateCommand(sql);
                var list = new List<User>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapUser(reader));
                return list;
            }
        }

        public User? GetUserById(int userId)
        {
            if (_isRemoteMode) return RemoteCall<User?>(nameof(GetUserById), userId);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand("SELECT * FROM Users WHERE Id = @id;", new SqliteParameter("@id", userId));
                using var reader = cmd.ExecuteReader();
                return reader.Read() ? MapUser(reader) : null;
            }
        }

        public bool EmailExistsForOtherUser(string email, int excludeUserId)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(EmailExistsForOtherUser), email, excludeUserId);
            lock (_lock)
            {
                EnsureConnectionOpen();
                long count = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE LOWER(Email) = LOWER(@email) AND Id <> @id;",
                    new SqliteParameter("@email", email),
                    new SqliteParameter("@id", excludeUserId)) ?? 0L);
                return count > 0;
            }
        }

        public void AdminUpdateUser(int userId, string fullName, string email, string roomNumber, string? newPasswordHash = null)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(AdminUpdateUser), userId, fullName, email, roomNumber, newPasswordHash); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                User? target = null;
                using (var find = CreateCommand("SELECT * FROM Users WHERE Id = @id;", new SqliteParameter("@id", userId)))
                using (var r = find.ExecuteReader())
                {
                    if (r.Read()) target = MapUser(r);
                }

                if (target is null)
                    throw new InvalidOperationException("User account was not found.");

                long dupEmail = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE LOWER(Email) = LOWER(@email) AND Id <> @id;",
                    new SqliteParameter("@email", email),
                    new SqliteParameter("@id", userId)) ?? 0L);
                if (dupEmail > 0)
                    throw new InvalidOperationException("Another account already uses this email address.");

                if (target.Role == UserRole.FloorIncharge && target.IsActive)
                {
                    long floorOccupied = (long)(ExecuteScalar(
                        "SELECT COUNT(*) FROM Users WHERE Role = @role AND IsActive = 1 AND LOWER(RoomNumber) = LOWER(@floor) AND Id <> @id;",
                        new SqliteParameter("@role", (int)UserRole.FloorIncharge),
                        new SqliteParameter("@floor", roomNumber),
                        new SqliteParameter("@id", userId)) ?? 0L);
                    if (floorOccupied > 0)
                        throw new InvalidOperationException($"{roomNumber} already has an active Floor Incharge.");
                }

                using var tx = _connection!.BeginTransaction();
                using (var upd = _connection.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = newPasswordHash is null
                        ? "UPDATE Users SET FullName = @name, Email = @email, RoomNumber = @room WHERE Id = @id;"
                        : "UPDATE Users SET FullName = @name, Email = @email, RoomNumber = @room, PasswordHash = @hash WHERE Id = @id;";
                    upd.Parameters.AddWithValue("@name", fullName);
                    upd.Parameters.AddWithValue("@email", email);
                    upd.Parameters.AddWithValue("@room", roomNumber);
                    upd.Parameters.AddWithValue("@id", userId);
                    if (newPasswordHash is not null)
                        upd.Parameters.AddWithValue("@hash", newPasswordHash);
                    upd.ExecuteNonQuery();
                }

                using (var syncAssignee = _connection.CreateCommand())
                {
                    syncAssignee.Transaction = tx;
                    syncAssignee.CommandText = "UPDATE Complaints SET AssignedToName = @name WHERE AssignedToId = @id;";
                    syncAssignee.Parameters.AddWithValue("@name", fullName);
                    syncAssignee.Parameters.AddWithValue("@id", userId);
                    syncAssignee.ExecuteNonQuery();
                }

                using (var syncStudent = _connection.CreateCommand())
                {
                    syncStudent.Transaction = tx;
                    syncStudent.CommandText = "UPDATE Complaints SET StudentName = @name WHERE StudentId = @id;";
                    syncStudent.Parameters.AddWithValue("@name", fullName);
                    syncStudent.Parameters.AddWithValue("@id", userId);
                    syncStudent.ExecuteNonQuery();
                }

                using (var syncRemarks = _connection.CreateCommand())
                {
                    syncRemarks.Transaction = tx;
                    syncRemarks.CommandText = "UPDATE ComplaintRemarks SET AuthorName = @name WHERE AuthorId = @id;";
                    syncRemarks.Parameters.AddWithValue("@name", fullName);
                    syncRemarks.Parameters.AddWithValue("@id", userId);
                    syncRemarks.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        public List<StaffSummary> GetAllAuthoritySummaries()
        {
            if (_isRemoteMode) return RemoteCall<List<StaffSummary>>(nameof(GetAllAuthoritySummaries));
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT
                        u.Id,
                        u.FullName,
                        u.StudentId,
                        u.Email,
                        u.HostelName,
                        u.RoomNumber,
                        u.Role,
                        u.IsActive,
                        u.CreatedAt,
                        (SELECT COUNT(*) FROM Complaints c WHERE c.AssignedToId = u.Id) AS AssignedTotal,
                        (SELECT COUNT(*) FROM Complaints c WHERE c.AssignedToId = u.Id AND c.Status IN (0, 1)) AS AssignedActive,
                        (SELECT COUNT(*) FROM Complaints c WHERE c.AssignedToId = u.Id AND c.Status = 2) AS AssignedResolved,
                        (SELECT COUNT(*) FROM ComplaintRemarks r WHERE r.AuthorId = u.Id) AS RemarksCount
                    FROM Users u
                    WHERE u.Role IN (@fi, @rt, @sw, @ad)
                    ORDER BY u.IsActive DESC, u.Role DESC, u.RoomNumber ASC, u.FullName ASC;",
                    new SqliteParameter("@fi", (int)UserRole.FloorIncharge),
                    new SqliteParameter("@rt", (int)UserRole.ResidentTutor),
                    new SqliteParameter("@sw", (int)UserRole.SeniorWarden),
                    new SqliteParameter("@ad", (int)UserRole.Admin));

                var list = new List<StaffSummary>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new StaffSummary
                    {
                        Id               = reader.GetInt32(reader.GetOrdinal("Id")),
                        FullName         = reader.GetString(reader.GetOrdinal("FullName")),
                        StaffId          = reader.GetString(reader.GetOrdinal("StudentId")),
                        Email            = reader.GetString(reader.GetOrdinal("Email")),
                        HostelName       = reader.GetString(reader.GetOrdinal("HostelName")),
                        Assignment       = reader.GetString(reader.GetOrdinal("RoomNumber")),
                        Role             = (UserRole)reader.GetInt32(reader.GetOrdinal("Role")),
                        IsActive         = reader.GetInt32(reader.GetOrdinal("IsActive")) == 1,
                        CreatedAt        = ParseUtcDate(reader.GetString(reader.GetOrdinal("CreatedAt"))),
                        AssignedTotal    = reader.GetInt32(reader.GetOrdinal("AssignedTotal")),
                        AssignedActive   = reader.GetInt32(reader.GetOrdinal("AssignedActive")),
                        AssignedResolved = reader.GetInt32(reader.GetOrdinal("AssignedResolved")),
                        RemarksCount     = reader.GetInt32(reader.GetOrdinal("RemarksCount"))
                    });
                }
                return list;
            }
        }

        public List<User> GetAllActiveAuthorities()
        {
            if (_isRemoteMode) return RemoteCall<List<User>>(nameof(GetAllActiveAuthorities));
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT * FROM Users
                    WHERE Role IN (@fi, @rt, @sw, @ad) AND IsActive = 1
                    ORDER BY Role DESC, RoomNumber ASC, FullName ASC;",
                    new SqliteParameter("@fi", (int)UserRole.FloorIncharge),
                    new SqliteParameter("@rt", (int)UserRole.ResidentTutor),
                    new SqliteParameter("@sw", (int)UserRole.SeniorWarden),
                    new SqliteParameter("@ad", (int)UserRole.Admin));

                var list = new List<User>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapUser(reader));
                return list;
            }
        }

        public bool HostelHasActiveSeniorWarden(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(HostelHasActiveSeniorWarden), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                long count = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE Role = @role AND IsActive = 1 AND LOWER(HostelName) = LOWER(@hostel);",
                    new SqliteParameter("@role", (int)UserRole.SeniorWarden),
                    new SqliteParameter("@hostel", hostelName)) ?? 0L);
                return count > 0;
            }
        }

        public List<User> GetAllStaffForHostel(string hostelName, bool includeInactive = false)
        {
            if (_isRemoteMode) return RemoteCall<List<User>>(nameof(GetAllStaffForHostel), hostelName, includeInactive);
            lock (_lock)
            {
                EnsureConnectionOpen();
                string sql = includeInactive
                    ? @"SELECT * FROM Users
                        WHERE Role IN (@fi, @rt, @sw) AND LOWER(HostelName) = LOWER(@hostel)
                        ORDER BY Role DESC, RoomNumber ASC, FullName ASC;"
                    : @"SELECT * FROM Users
                        WHERE Role IN (@fi, @rt, @sw) AND IsActive = 1 AND LOWER(HostelName) = LOWER(@hostel)
                        ORDER BY Role DESC, RoomNumber ASC, FullName ASC;";

                using var cmd = CreateCommand(
                    sql,
                    new SqliteParameter("@fi", (int)UserRole.FloorIncharge),
                    new SqliteParameter("@rt", (int)UserRole.ResidentTutor),
                    new SqliteParameter("@sw", (int)UserRole.SeniorWarden),
                    new SqliteParameter("@hostel", hostelName));

                var list = new List<User>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapUser(reader));
                return list;
            }
        }

        public List<StaffSummary> GetStaffWorkloadSummaries(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<List<StaffSummary>>(nameof(GetStaffWorkloadSummaries), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT
                        u.Id,
                        u.FullName,
                        u.StudentId,
                        u.Email,
                        u.HostelName,
                        u.RoomNumber,
                        u.Role,
                        u.IsActive,
                        u.CreatedAt,
                        (SELECT COUNT(*) FROM Complaints c
                         WHERE c.AssignedToId = u.Id AND LOWER(c.HostelName) = LOWER(@hostel)) AS AssignedTotal,
                        (SELECT COUNT(*) FROM Complaints c
                         WHERE c.AssignedToId = u.Id AND LOWER(c.HostelName) = LOWER(@hostel)
                           AND c.Status IN (0, 1)) AS AssignedActive,
                        (SELECT COUNT(*) FROM Complaints c
                         WHERE c.AssignedToId = u.Id AND LOWER(c.HostelName) = LOWER(@hostel)
                           AND c.Status = 2) AS AssignedResolved,
                        (SELECT COUNT(*) FROM ComplaintRemarks r
                         INNER JOIN Complaints c ON c.Id = r.ComplaintId
                         WHERE r.AuthorId = u.Id AND LOWER(c.HostelName) = LOWER(@hostel)) AS RemarksCount
                    FROM Users u
                    WHERE u.Role IN (@fi, @rt)
                      AND LOWER(u.HostelName) = LOWER(@hostel)
                    ORDER BY u.IsActive DESC, u.Role DESC, u.RoomNumber ASC, u.FullName ASC;",
                    new SqliteParameter("@fi", (int)UserRole.FloorIncharge),
                    new SqliteParameter("@rt", (int)UserRole.ResidentTutor),
                    new SqliteParameter("@hostel", hostelName));

                var list = new List<StaffSummary>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new StaffSummary
                    {
                        Id               = reader.GetInt32(reader.GetOrdinal("Id")),
                        FullName         = reader.GetString(reader.GetOrdinal("FullName")),
                        StaffId          = reader.GetString(reader.GetOrdinal("StudentId")),
                        Email            = reader.GetString(reader.GetOrdinal("Email")),
                        HostelName       = reader.GetString(reader.GetOrdinal("HostelName")),
                        Assignment       = reader.GetString(reader.GetOrdinal("RoomNumber")),
                        Role             = (UserRole)reader.GetInt32(reader.GetOrdinal("Role")),
                        IsActive         = reader.GetInt32(reader.GetOrdinal("IsActive")) == 1,
                        CreatedAt        = ParseUtcDate(reader.GetString(reader.GetOrdinal("CreatedAt"))),
                        AssignedTotal    = reader.GetInt32(reader.GetOrdinal("AssignedTotal")),
                        AssignedActive   = reader.GetInt32(reader.GetOrdinal("AssignedActive")),
                        AssignedResolved = reader.GetInt32(reader.GetOrdinal("AssignedResolved")),
                        RemarksCount     = reader.GetInt32(reader.GetOrdinal("RemarksCount"))
                    });
                }
                return list;
            }
        }

        public void SetUserActiveStatus(int userId, bool isActive)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(SetUserActiveStatus), userId, isActive); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();

                User? target = null;
                using (var find = CreateCommand("SELECT * FROM Users WHERE Id = @id;", new SqliteParameter("@id", userId)))
                using (var r = find.ExecuteReader())
                {
                    if (r.Read()) target = MapUser(r);
                }

                if (target is null)
                    throw new InvalidOperationException("User account was not found.");

                if (isActive && !target.IsActive)
                {
                    if (target.Role == UserRole.FloorIncharge)
                    {
                        int current = GetUserCountByRoleInternal(UserRole.FloorIncharge);
                        if (current >= AppSettings.MaxFloorIncharges)
                            throw new InvalidOperationException($"Cannot reactivate: maximum limit of {AppSettings.MaxFloorIncharges} active Floor Incharges reached.");

                        long floorOccupied = (long)(ExecuteScalar(
                            "SELECT COUNT(*) FROM Users WHERE Role = @role AND IsActive = 1 AND LOWER(RoomNumber) = LOWER(@floor) AND Id <> @id;",
                            new SqliteParameter("@role", (int)UserRole.FloorIncharge),
                            new SqliteParameter("@floor", target.RoomNumber),
                            new SqliteParameter("@id", userId)) ?? 0L);
                        if (floorOccupied > 0)
                            throw new InvalidOperationException($"Cannot reactivate: {target.RoomNumber} already has an active Floor Incharge.");
                    }
                    else if (target.Role == UserRole.ResidentTutor)
                    {
                        int current = GetUserCountByRoleInternal(UserRole.ResidentTutor);
                        if (current >= AppSettings.MaxResidentTutors)
                            throw new InvalidOperationException($"Cannot reactivate: maximum limit of {AppSettings.MaxResidentTutors} active Resident Tutor reached.");
                    }
                    else if (target.Role == UserRole.SeniorWarden)
                    {
                        int current = GetUserCountByRoleInternal(UserRole.SeniorWarden);
                        if (current >= AppSettings.MaxSeniorWardens)
                            throw new InvalidOperationException($"Cannot reactivate: maximum limit of {AppSettings.MaxSeniorWardens} active Senior Warden reached.");
                    }
                    else if (target.Role == UserRole.Admin)
                    {
                        int current = GetUserCountByRoleInternal(UserRole.Admin);
                        if (current >= AppSettings.MaxAdmins)
                            throw new InvalidOperationException($"Cannot reactivate: maximum limit of {AppSettings.MaxAdmins} active Admin account reached.");
                    }
                }
                else if (!isActive && target.IsActive && target.Role == UserRole.Admin)
                {
                    int current = GetUserCountByRoleInternal(UserRole.Admin);
                    if (current <= 1)
                        throw new InvalidOperationException("Cannot deactivate the last active Admin account.");
                }

                ExecuteNonQuery(
                    "UPDATE Users SET IsActive = @active WHERE Id = @id;",
                    new SqliteParameter("@active", isActive ? 1 : 0),
                    new SqliteParameter("@id", userId));
            }
        }

        public bool HostelHasActiveResidentTutor(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(HostelHasActiveResidentTutor), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                long count = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE Role = @role AND IsActive = 1 AND LOWER(HostelName) = LOWER(@hostel);",
                    new SqliteParameter("@role", (int)UserRole.ResidentTutor),
                    new SqliteParameter("@hostel", hostelName)) ?? 0L);
                return count > 0;
            }
        }

        public List<User> GetFloorIncharges()
        {
            if (_isRemoteMode) return RemoteCall<List<User>>(nameof(GetFloorIncharges));
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(
                    "SELECT * FROM Users WHERE Role = @role AND IsActive = 1 ORDER BY RoomNumber ASC, Id ASC;",
                    new SqliteParameter("@role", (int)UserRole.FloorIncharge));

                var list = new List<User>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapUser(reader));
                return list;
            }
        }

        public bool FloorHasActiveIncharge(string floorName)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(FloorHasActiveIncharge), floorName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                long count = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Users WHERE Role = @role AND IsActive = 1 AND LOWER(RoomNumber) = LOWER(@floor);",
                    new SqliteParameter("@role", (int)UserRole.FloorIncharge),
                    new SqliteParameter("@floor", floorName)) ?? 0L);
                return count > 0;
            }
        }

        public void DeactivateUser(int userId)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(DeactivateUser), userId); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(
                    "UPDATE Users SET IsActive = 0 WHERE Id = @id;",
                    new SqliteParameter("@id", userId));
            }
        }

        public int CreateComplaint(Complaint complaint)
        {
            if (_isRemoteMode) return RemoteCall<int>(nameof(CreateComplaint), complaint);
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(@"
                    INSERT INTO Complaints
                        (ComplaintNumber, Title, Description, Category, HostelName, FloorName,
                         RoomNumber, Urgency, DuplicateCount, Status, StudentId, StudentName,
                         AssignedToId, AssignedToName, ImagePath, ImageData, CreatedAt)
                    VALUES
                        (@num, @title, @desc, @cat, @hostel, @floor,
                         @room, @urg, @dup, @stat, @sid, @sname,
                         @aid, @aname, @imgpath, @imgdata, @created);",
                    new SqliteParameter("@num",     complaint.ComplaintNumber),
                    new SqliteParameter("@title",   complaint.Title),
                    new SqliteParameter("@desc",    complaint.Description),
                    new SqliteParameter("@cat",     complaint.Category),
                    new SqliteParameter("@hostel",  complaint.HostelName),
                    new SqliteParameter("@floor",   complaint.FloorName),
                    new SqliteParameter("@room",    complaint.RoomNumber),
                    new SqliteParameter("@urg",     (int)complaint.Urgency),
                    new SqliteParameter("@dup",     complaint.DuplicateCount),
                    new SqliteParameter("@stat",    (int)complaint.Status),
                    new SqliteParameter("@sid",     complaint.StudentId),
                    new SqliteParameter("@sname",   complaint.StudentName),
                    new SqliteParameter("@aid",     (object?)complaint.AssignedToId ?? DBNull.Value),
                    new SqliteParameter("@aname",   complaint.AssignedToName ?? ""),
                    new SqliteParameter("@imgpath", (object?)complaint.ImagePath ?? DBNull.Value),
                    new SqliteParameter("@imgdata", (object?)complaint.ImageData ?? DBNull.Value),
                    new SqliteParameter("@created", complaint.CreatedAt.ToString("o")));

                return (int)(long)(ExecuteScalar("SELECT last_insert_rowid();") ?? 0L);
            }
        }

        public bool MergeComplaintReport(int complaintId, int studentId)
        {
            if (_isRemoteMode) return RemoteCall<bool>(nameof(MergeComplaintReport), complaintId, studentId);
            lock (_lock)
            {
                EnsureConnectionOpen();

                long isOwner = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM Complaints WHERE Id = @cid AND StudentId = @sid;",
                    new SqliteParameter("@cid", complaintId),
                    new SqliteParameter("@sid", studentId)) ?? 0L);
                if (isOwner > 0) return false;

                long alreadyJoined = (long)(ExecuteScalar(
                    "SELECT COUNT(*) FROM ComplaintSupporters WHERE ComplaintId = @cid AND StudentId = @sid;",
                    new SqliteParameter("@cid", complaintId),
                    new SqliteParameter("@sid", studentId)) ?? 0L);
                if (alreadyJoined > 0) return false;

                using var tx = _connection!.BeginTransaction();
                using (var ins = _connection.CreateCommand())
                {
                    ins.Transaction = tx;
                    ins.CommandText = "INSERT INTO ComplaintSupporters (ComplaintId, StudentId) VALUES (@cid, @sid);";
                    ins.Parameters.AddWithValue("@cid", complaintId);
                    ins.Parameters.AddWithValue("@sid", studentId);
                    ins.ExecuteNonQuery();
                }
                using (var upd = _connection.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = @"
                        UPDATE Complaints
                        SET DuplicateCount = DuplicateCount + 1,
                            UpdatedAt      = datetime('now')
                        WHERE Id = @cid;";
                    upd.Parameters.AddWithValue("@cid", complaintId);
                    upd.ExecuteNonQuery();
                }
                tx.Commit();
                return true;
            }
        }

        public HashSet<int> GetSupportedComplaintIds(int studentId)
        {
            if (_isRemoteMode) return RemoteCall<HashSet<int>>(nameof(GetSupportedComplaintIds), studentId);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(
                    "SELECT ComplaintId FROM ComplaintSupporters WHERE StudentId = @sid;",
                    new SqliteParameter("@sid", studentId));

                var set = new HashSet<int>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) set.Add(reader.GetInt32(0));
                return set;
            }
        }

        public void IncrementDuplicateCount(int complaintId)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(IncrementDuplicateCount), complaintId); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(@"
                    UPDATE Complaints
                    SET DuplicateCount = DuplicateCount + 1,
                        UpdatedAt      = datetime('now')
                    WHERE Id = @id;",
                    new SqliteParameter("@id", complaintId));
            }
        }

        public void UpdateComplaintStatus(int complaintId, ComplaintStatus status)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(UpdateComplaintStatus), complaintId, status); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(@"
                    UPDATE Complaints
                    SET Status    = @status,
                        UpdatedAt = datetime('now')
                    WHERE Id = @id;",
                    new SqliteParameter("@status", (int)status),
                    new SqliteParameter("@id",     complaintId));
            }
        }

        public List<Complaint> GetComplaintsByStudent(int studentId)
        {
            if (_isRemoteMode) return RemoteCall<List<Complaint>>(nameof(GetComplaintsByStudent), studentId);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT DISTINCT c.* FROM Complaints c
                    LEFT JOIN ComplaintSupporters cs ON c.Id = cs.ComplaintId
                    WHERE c.StudentId = @sid OR cs.StudentId = @sid
                    ORDER BY c.CreatedAt DESC;",
                    new SqliteParameter("@sid", studentId));

                var list = new List<Complaint>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapComplaint(reader));
                return list;
            }
        }

        public List<Complaint> GetAllComplaints()
        {
            if (_isRemoteMode) return RemoteCall<List<Complaint>>(nameof(GetAllComplaints));
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand("SELECT * FROM Complaints ORDER BY CreatedAt DESC;");
                var list = new List<Complaint>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapComplaint(reader));
                return list;
            }
        }

        public List<Complaint> GetComplaintsForHostel(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<List<Complaint>>(nameof(GetComplaintsForHostel), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(
                    "SELECT * FROM Complaints WHERE LOWER(HostelName) = LOWER(@hostel) ORDER BY CreatedAt DESC;",
                    new SqliteParameter("@hostel", hostelName));
                var list = new List<Complaint>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapComplaint(reader));
                return list;
            }
        }

        public void AssignComplaintToUser(int complaintId, int assigneeId, string assigneeName, string assigneeRole) =>
            AssignComplaintToUser(complaintId, assigneeId, assigneeName, assigneeRole, assigneeId, assigneeName, assigneeRole, null);

        public void AssignComplaintToUser(
            int complaintId,
            int assigneeId,
            string assigneeName,
            string assigneeRole,
            int assignedById,
            string assignedByName,
            string assignedByRole,
            string? note = null)
        {
            if (_isRemoteMode)
            {
                RemoteCallVoid(nameof(AssignComplaintToUser), complaintId, assigneeId, assigneeName, assigneeRole, assignedById, assignedByName, assignedByRole, note);
                return;
            }
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection!.BeginTransaction();

                ComplaintStatus? currentStatus = null;
                using (var statusCmd = _connection.CreateCommand())
                {
                    statusCmd.Transaction = tx;
                    statusCmd.CommandText = "SELECT Status FROM Complaints WHERE Id = @cid;";
                    statusCmd.Parameters.AddWithValue("@cid", complaintId);
                    var raw = statusCmd.ExecuteScalar();
                    if (raw != null && raw != DBNull.Value)
                        currentStatus = (ComplaintStatus)(long)raw;
                }

                using (var upd = _connection.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = @"
                        UPDATE Complaints
                        SET AssignedToId   = @aid,
                            AssignedToName = @aname,
                            UpdatedAt      = datetime('now')
                        WHERE Id = @cid;";
                    upd.Parameters.AddWithValue("@aid", assigneeId);
                    upd.Parameters.AddWithValue("@aname", assigneeName);
                    upd.Parameters.AddWithValue("@cid", complaintId);
                    upd.ExecuteNonQuery();
                }

                string remarkText = assignedById == assigneeId
                    ? $"Assigned complaint to {assigneeRole} ({assigneeName})."
                    : $"Delegated complaint to {assigneeRole} ({assigneeName}).";

                if (!string.IsNullOrWhiteSpace(note))
                    remarkText += $" Note: {note.Trim()}";

                InsertRemarkInternal(
                    tx,
                    complaintId,
                    assignedById,
                    assignedByName,
                    assignedByRole,
                    remarkText,
                    currentStatus);

                tx.Commit();
            }
        }

        public void UpdateComplaintUrgency(
            int complaintId,
            UrgencyLevel newUrgency,
            int authorId,
            string authorName,
            string authorRole,
            string? remark = null)
        {
            if (_isRemoteMode)
            {
                RemoteCallVoid(nameof(UpdateComplaintUrgency), complaintId, newUrgency, authorId, authorName, authorRole, remark);
                return;
            }
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection!.BeginTransaction();

                UrgencyLevel oldUrgency = newUrgency;
                ComplaintStatus? currentStatus = null;
                using (var curCmd = _connection.CreateCommand())
                {
                    curCmd.Transaction = tx;
                    curCmd.CommandText = "SELECT Urgency, Status FROM Complaints WHERE Id = @cid;";
                    curCmd.Parameters.AddWithValue("@cid", complaintId);
                    using var r = curCmd.ExecuteReader();
                    if (r.Read())
                    {
                        oldUrgency = (UrgencyLevel)r.GetInt32(0);
                        currentStatus = (ComplaintStatus)r.GetInt32(1);
                    }
                }

                using (var upd = _connection.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = @"
                        UPDATE Complaints
                        SET Urgency   = @urg,
                            UpdatedAt = datetime('now')
                        WHERE Id = @cid;";
                    upd.Parameters.AddWithValue("@urg", (int)newUrgency);
                    upd.Parameters.AddWithValue("@cid", complaintId);
                    upd.ExecuteNonQuery();
                }

                string actionWord = (int)newUrgency > (int)oldUrgency ? "Escalated" : "Adjusted";
                string text = $"{actionWord} urgency from {oldUrgency} to {newUrgency}.";
                if (!string.IsNullOrWhiteSpace(remark))
                    text += $" {remark.Trim()}";

                InsertRemarkInternal(tx, complaintId, authorId, authorName, authorRole, text, currentStatus);
                tx.Commit();
            }
        }

        public void UpdateComplaintWithRemark(
            int complaintId,
            ComplaintStatus newStatus,
            int authorId,
            string authorName,
            string authorRole,
            string? remark,
            bool assignIfUnassigned = false)
        {
            if (_isRemoteMode)
            {
                RemoteCallVoid(nameof(UpdateComplaintWithRemark), complaintId, newStatus, authorId, authorName, authorRole, remark, assignIfUnassigned);
                return;
            }
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection!.BeginTransaction();

                using (var upd = _connection.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = assignIfUnassigned
                        ? @"
                            UPDATE Complaints
                            SET Status         = @status,
                                AssignedToId   = COALESCE(AssignedToId, @aid),
                                AssignedToName = CASE WHEN AssignedToId IS NULL THEN @aname ELSE AssignedToName END,
                                UpdatedAt      = datetime('now')
                            WHERE Id = @cid;"
                        : @"
                            UPDATE Complaints
                            SET Status    = @status,
                                UpdatedAt = datetime('now')
                            WHERE Id = @cid;";
                    upd.Parameters.AddWithValue("@status", (int)newStatus);
                    upd.Parameters.AddWithValue("@cid", complaintId);
                    if (assignIfUnassigned)
                    {
                        upd.Parameters.AddWithValue("@aid", authorId);
                        upd.Parameters.AddWithValue("@aname", authorName);
                    }
                    upd.ExecuteNonQuery();
                }

                string statusText = newStatus switch
                {
                    ComplaintStatus.Pending    => "Pending",
                    ComplaintStatus.InProgress => "In Progress",
                    ComplaintStatus.Resolved   => "Resolved",
                    ComplaintStatus.Rejected   => "Rejected",
                    _                          => newStatus.ToString()
                };

                string entryText = string.IsNullOrWhiteSpace(remark)
                    ? $"Status updated to {statusText}."
                    : $"[{statusText}] {remark.Trim()}";

                InsertRemarkInternal(tx, complaintId, authorId, authorName, authorRole, entryText, newStatus);
                tx.Commit();
            }
        }

        public void AddComplaintRemark(
            int complaintId,
            int authorId,
            string authorName,
            string authorRole,
            string remark,
            ComplaintStatus? statusSnapshot)
        {
            if (string.IsNullOrWhiteSpace(remark)) return;
            if (_isRemoteMode)
            {
                RemoteCallVoid(nameof(AddComplaintRemark), complaintId, authorId, authorName, authorRole, remark, statusSnapshot);
                return;
            }

            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection!.BeginTransaction();

                using (var upd = _connection.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = "UPDATE Complaints SET UpdatedAt = datetime('now') WHERE Id = @cid;";
                    upd.Parameters.AddWithValue("@cid", complaintId);
                    upd.ExecuteNonQuery();
                }

                InsertRemarkInternal(tx, complaintId, authorId, authorName, authorRole, remark.Trim(), statusSnapshot);
                tx.Commit();
            }
        }

        public List<ComplaintRemark> GetComplaintRemarks(int complaintId)
        {
            if (_isRemoteMode) return RemoteCall<List<ComplaintRemark>>(nameof(GetComplaintRemarks), complaintId);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT * FROM ComplaintRemarks
                    WHERE ComplaintId = @cid
                    ORDER BY CreatedAt DESC, Id DESC;",
                    new SqliteParameter("@cid", complaintId));

                var list = new List<ComplaintRemark>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapComplaintRemark(reader));
                return list;
            }
        }

        public void DeleteComplaint(int complaintId)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(DeleteComplaint), complaintId); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection!.BeginTransaction();
                using (var delSup = _connection.CreateCommand())
                {
                    delSup.Transaction = tx;
                    delSup.CommandText = "DELETE FROM ComplaintSupporters WHERE ComplaintId = @cid;";
                    delSup.Parameters.AddWithValue("@cid", complaintId);
                    delSup.ExecuteNonQuery();
                }
                using (var delRem = _connection.CreateCommand())
                {
                    delRem.Transaction = tx;
                    delRem.CommandText = "DELETE FROM ComplaintRemarks WHERE ComplaintId = @cid;";
                    delRem.Parameters.AddWithValue("@cid", complaintId);
                    delRem.ExecuteNonQuery();
                }
                using (var delComp = _connection.CreateCommand())
                {
                    delComp.Transaction = tx;
                    delComp.CommandText = "DELETE FROM Complaints WHERE Id = @cid;";
                    delComp.Parameters.AddWithValue("@cid", complaintId);
                    delComp.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        public List<ComplaintRemark> GetAllComplaintRemarks()
        {
            if (_isRemoteMode) return RemoteCall<List<ComplaintRemark>>(nameof(GetAllComplaintRemarks));
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT * FROM ComplaintRemarks
                    ORDER BY CreatedAt DESC, Id DESC;");

                var list = new List<ComplaintRemark>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapComplaintRemark(reader));
                return list;
            }
        }

        public void LogSystemAudit(
            int? actorId,
            string actorName,
            string actorRole,
            string action,
            string target,
            string details)
        {
            if (_isRemoteMode)
            {
                RemoteCallVoid(nameof(LogSystemAudit), actorId, actorName, actorRole, action, target, details);
                return;
            }
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(@"
                    INSERT INTO SystemAuditLogs (ActorId, ActorName, ActorRole, Action, Target, Details, CreatedAt)
                    VALUES (@aid, @aname, @arole, @action, @target, @details, @created);",
                    new SqliteParameter("@aid",     (object?)actorId ?? DBNull.Value),
                    new SqliteParameter("@aname",   actorName ?? ""),
                    new SqliteParameter("@arole",   actorRole ?? ""),
                    new SqliteParameter("@action",  action ?? ""),
                    new SqliteParameter("@target",  target ?? ""),
                    new SqliteParameter("@details", details ?? ""),
                    new SqliteParameter("@created", DateTime.UtcNow.ToString("o")));
            }
        }

        public List<SystemAuditLog> GetSystemAuditLogs(int limit = 500)
        {
            if (_isRemoteMode) return RemoteCall<List<SystemAuditLog>>(nameof(GetSystemAuditLogs), limit);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(
                    "SELECT * FROM SystemAuditLogs ORDER BY CreatedAt DESC, Id DESC LIMIT @limit;",
                    new SqliteParameter("@limit", limit));

                var list = new List<SystemAuditLog>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    int aidOrd = reader.GetOrdinal("ActorId");
                    list.Add(new SystemAuditLog
                    {
                        Id        = reader.GetInt32(reader.GetOrdinal("Id")),
                        ActorId   = reader.IsDBNull(aidOrd) ? null : reader.GetInt32(aidOrd),
                        ActorName = reader.GetString(reader.GetOrdinal("ActorName")),
                        ActorRole = reader.GetString(reader.GetOrdinal("ActorRole")),
                        Action    = reader.GetString(reader.GetOrdinal("Action")),
                        Target    = reader.GetString(reader.GetOrdinal("Target")),
                        Details   = reader.GetString(reader.GetOrdinal("Details")),
                        CreatedAt = ParseUtcDate(reader.GetString(reader.GetOrdinal("CreatedAt")))
                    });
                }
                return list;
            }
        }

        public List<NetworkDevice> GetNetworkDevices()
        {
            if (_isRemoteMode) return RemoteCall<List<NetworkDevice>>(nameof(GetNetworkDevices));
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand("SELECT * FROM NetworkDevices ORDER BY HostelName ASC, FloorName ASC, DeviceLabel ASC;");
                var list = new List<NetworkDevice>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    int latOrd  = reader.GetOrdinal("LastLatencyMs");
                    int lossOrd = reader.GetOrdinal("LastLossPct");
                    int chkOrd  = reader.GetOrdinal("LastCheckedAt");
                    list.Add(new NetworkDevice
                    {
                        Id            = reader.GetInt32(reader.GetOrdinal("Id")),
                        HostelName    = reader.GetString(reader.GetOrdinal("HostelName")),
                        FloorName     = reader.GetString(reader.GetOrdinal("FloorName")),
                        DeviceLabel   = reader.GetString(reader.GetOrdinal("DeviceLabel")),
                        IpAddress     = reader.GetString(reader.GetOrdinal("IpAddress")),
                        LastLatencyMs = reader.IsDBNull(latOrd) ? null : reader.GetDouble(latOrd),
                        LastLossPct   = reader.IsDBNull(lossOrd) ? null : reader.GetInt32(lossOrd),
                        LastStatus    = reader.GetString(reader.GetOrdinal("LastStatus")),
                        LastCheckedAt = reader.IsDBNull(chkOrd) ? null : ParseUtcDate(reader.GetString(chkOrd))
                    });
                }
                return list;
            }
        }

        public int UpsertNetworkDevice(NetworkDevice device)
        {
            if (_isRemoteMode) return RemoteCall<int>(nameof(UpsertNetworkDevice), device);
            lock (_lock)
            {
                EnsureConnectionOpen();
                if (device.Id > 0)
                {
                    ExecuteNonQuery(@"
                        UPDATE NetworkDevices
                        SET HostelName = @hostel, FloorName = @floor, DeviceLabel = @label, IpAddress = @ip
                        WHERE Id = @id;",
                        new SqliteParameter("@hostel", device.HostelName),
                        new SqliteParameter("@floor",  device.FloorName),
                        new SqliteParameter("@label",  device.DeviceLabel),
                        new SqliteParameter("@ip",     device.IpAddress),
                        new SqliteParameter("@id",     device.Id));
                    return device.Id;
                }

                ExecuteNonQuery(@"
                    INSERT INTO NetworkDevices (HostelName, FloorName, DeviceLabel, IpAddress, LastStatus)
                    VALUES (@hostel, @floor, @label, @ip, 'Untested');",
                    new SqliteParameter("@hostel", device.HostelName),
                    new SqliteParameter("@floor",  device.FloorName),
                    new SqliteParameter("@label",  device.DeviceLabel),
                    new SqliteParameter("@ip",     device.IpAddress));
                return (int)(long)(ExecuteScalar("SELECT last_insert_rowid();") ?? 0L);
            }
        }

        public void UpdateNetworkDevicePing(int deviceId, double? avgLatencyMs, int lossPct, string status)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(UpdateNetworkDevicePing), deviceId, avgLatencyMs, lossPct, status); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(@"
                    UPDATE NetworkDevices
                    SET LastLatencyMs = @lat,
                        LastLossPct   = @loss,
                        LastStatus    = @status,
                        LastCheckedAt = @checked
                    WHERE Id = @id;",
                    new SqliteParameter("@lat",     (object?)avgLatencyMs ?? DBNull.Value),
                    new SqliteParameter("@loss",    lossPct),
                    new SqliteParameter("@status",  status),
                    new SqliteParameter("@checked", DateTime.UtcNow.ToString("o")),
                    new SqliteParameter("@id",      deviceId));
            }
        }

        public void DeleteNetworkDevice(int deviceId)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(DeleteNetworkDevice), deviceId); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery("DELETE FROM NetworkDevices WHERE Id = @id;", new SqliteParameter("@id", deviceId));
            }
        }

        public DatabaseStats GetDatabaseStats()
        {
            if (_isRemoteMode) return RemoteCall<DatabaseStats>(nameof(GetDatabaseStats));
            lock (_lock)
            {
                EnsureConnectionOpen();
                long dbSize = File.Exists(_dbPath) ? new FileInfo(_dbPath).Length : 0;

                int uploadCount = 0;
                long uploadBytes = 0;
                if (Directory.Exists(AppSettings.UploadsDirectory))
                {
                    var files = Directory.GetFiles(AppSettings.UploadsDirectory);
                    uploadCount = files.Length;
                    foreach (var f in files)
                    {
                        try { uploadBytes += new FileInfo(f).Length; } catch { }
                    }
                }

                return new DatabaseStats
                {
                    DatabasePath        = _dbPath,
                    DatabaseSizeBytes   = dbSize,
                    UploadsPath         = AppSettings.UploadsDirectory,
                    UploadsFileCount    = uploadCount,
                    UploadsSizeBytes    = uploadBytes,
                    TotalUsers          = (int)(long)(ExecuteScalar("SELECT COUNT(*) FROM Users;") ?? 0L),
                    ActiveUsers         = (int)(long)(ExecuteScalar("SELECT COUNT(*) FROM Users WHERE IsActive = 1;") ?? 0L),
                    TotalComplaints     = (int)(long)(ExecuteScalar("SELECT COUNT(*) FROM Complaints;") ?? 0L),
                    TotalSupporters     = (int)(long)(ExecuteScalar("SELECT COUNT(*) FROM ComplaintSupporters;") ?? 0L),
                    TotalRemarks        = (int)(long)(ExecuteScalar("SELECT COUNT(*) FROM ComplaintRemarks;") ?? 0L),
                    TotalAuditLogs      = (int)(long)(ExecuteScalar("SELECT COUNT(*) FROM SystemAuditLogs;") ?? 0L),
                    TotalNetworkDevices = (int)(long)(ExecuteScalar("SELECT COUNT(*) FROM NetworkDevices;") ?? 0L)
                };
            }
        }

        public void BackupDatabase(string destinationPath)
        {
            if (_isRemoteMode)
            {
                byte[] bytes = RemoteCall<byte[]>("GetDatabaseBackupBytes");
                File.WriteAllBytes(destinationPath, bytes);
                return;
            }
            lock (_lock)
            {
                EnsureConnectionOpen();
                if (File.Exists(destinationPath))
                    File.Delete(destinationPath);

                string safePath = destinationPath.Replace("'", "''");
                ExecuteNonQuery($"VACUUM INTO '{safePath}';");
            }
        }

        public void OptimizeDatabase()
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(OptimizeDatabase)); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery("PRAGMA optimize;");
                ExecuteNonQuery("VACUUM;");
            }
        }

        public List<string> GetOrphanedUploadFiles()
        {
            if (_isRemoteMode) return RemoteCall<List<string>>(nameof(GetOrphanedUploadFiles));
            lock (_lock)
            {
                EnsureConnectionOpen();
                var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var cmd = CreateCommand("SELECT ImagePath FROM Complaints WHERE ImagePath IS NOT NULL AND ImagePath <> '';"))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string p = reader.GetString(0);
                        referenced.Add(Path.GetFullPath(p));
                    }
                }

                var orphans = new List<string>();
                if (!Directory.Exists(AppSettings.UploadsDirectory)) return orphans;

                foreach (var file in Directory.GetFiles(AppSettings.UploadsDirectory))
                {
                    if (!referenced.Contains(Path.GetFullPath(file)))
                        orphans.Add(file);
                }
                return orphans;
            }
        }

        public int DeleteOrphanedUploadFiles()
        {
            if (_isRemoteMode) return RemoteCall<int>(nameof(DeleteOrphanedUploadFiles));
            var orphans = GetOrphanedUploadFiles();
            int deleted = 0;
            foreach (var file in orphans)
            {
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch { }
            }
            return deleted;
        }

        public List<ComplaintRemark> GetAllComplaintRemarksForHostel(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<List<ComplaintRemark>>(nameof(GetAllComplaintRemarksForHostel), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT r.* FROM ComplaintRemarks r
                    INNER JOIN Complaints c ON c.Id = r.ComplaintId
                    WHERE LOWER(c.HostelName) = LOWER(@hostel)
                    ORDER BY r.CreatedAt DESC, r.Id DESC;",
                    new SqliteParameter("@hostel", hostelName));

                var list = new List<ComplaintRemark>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(MapComplaintRemark(reader));
                return list;
            }
        }

        public List<StudentSummary> GetAllStudentsInHostel(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<List<StudentSummary>>(nameof(GetAllStudentsInHostel), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT
                        u.Id,
                        u.FullName,
                        u.StudentId,
                        u.Email,
                        u.HostelName,
                        u.RoomNumber,
                        u.CreatedAt,
                        COUNT(DISTINCT c.Id) AS TotalComplaints,
                        COUNT(DISTINCT CASE WHEN c.Status IN (0, 1) THEN c.Id END) AS ActiveComplaints,
                        COUNT(DISTINCT CASE WHEN c.Urgency = 4 AND c.Status IN (0, 1) THEN c.Id END) AS EmergencyComplaints
                    FROM Users u
                    LEFT JOIN Complaints c ON (
                        (c.StudentId = u.Id
                        OR EXISTS (
                            SELECT 1 FROM ComplaintSupporters cs
                            WHERE cs.ComplaintId = c.Id AND cs.StudentId = u.Id
                        ))
                        AND LOWER(c.HostelName) = LOWER(@hostel)
                    )
                    WHERE u.Role = @studentRole
                      AND u.IsActive = 1
                      AND LOWER(u.HostelName) = LOWER(@hostel)
                    GROUP BY u.Id, u.FullName, u.StudentId, u.Email, u.HostelName, u.RoomNumber, u.CreatedAt
                    ORDER BY ActiveComplaints DESC, u.FullName ASC;",
                    new SqliteParameter("@studentRole", (object)(int)UserRole.Student),
                    new SqliteParameter("@hostel", hostelName));

                var list = new List<StudentSummary>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new StudentSummary
                    {
                        Id                  = reader.GetInt32(reader.GetOrdinal("Id")),
                        FullName            = reader.GetString(reader.GetOrdinal("FullName")),
                        RegistrationNumber  = reader.GetString(reader.GetOrdinal("StudentId")),
                        Email               = reader.GetString(reader.GetOrdinal("Email")),
                        HostelName          = reader.GetString(reader.GetOrdinal("HostelName")),
                        RoomNumber          = reader.GetString(reader.GetOrdinal("RoomNumber")),
                        CreatedAt           = ParseUtcDate(reader.GetString(reader.GetOrdinal("CreatedAt"))),
                        TotalComplaints     = reader.GetInt32(reader.GetOrdinal("TotalComplaints")),
                        ActiveComplaints    = reader.GetInt32(reader.GetOrdinal("ActiveComplaints")),
                        EmergencyComplaints = reader.GetInt32(reader.GetOrdinal("EmergencyComplaints"))
                    });
                }
                return list;
            }
        }

        public List<StudentSummary> GetStudentsForHostelComplaints(string hostelName)
        {
            if (_isRemoteMode) return RemoteCall<List<StudentSummary>>(nameof(GetStudentsForHostelComplaints), hostelName);
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT
                        u.Id,
                        u.FullName,
                        u.StudentId,
                        u.Email,
                        u.HostelName,
                        u.RoomNumber,
                        u.CreatedAt,
                        COUNT(DISTINCT c.Id) AS TotalComplaints,
                        COUNT(DISTINCT CASE WHEN c.Status IN (0, 1) THEN c.Id END) AS ActiveComplaints,
                        COUNT(DISTINCT CASE WHEN c.Urgency = 4 AND c.Status IN (0, 1) THEN c.Id END) AS EmergencyComplaints
                    FROM Users u
                    INNER JOIN Complaints c ON (
                        c.StudentId = u.Id
                        OR EXISTS (
                            SELECT 1 FROM ComplaintSupporters cs
                            WHERE cs.ComplaintId = c.Id AND cs.StudentId = u.Id
                        )
                    )
                    WHERE u.Role = @studentRole
                      AND u.IsActive = 1
                      AND LOWER(c.HostelName) = LOWER(@hostel)
                    GROUP BY u.Id, u.FullName, u.StudentId, u.Email, u.HostelName, u.RoomNumber, u.CreatedAt
                    ORDER BY ActiveComplaints DESC, u.FullName ASC;",
                    new SqliteParameter("@studentRole", (object)(int)UserRole.Student),
                    new SqliteParameter("@hostel", hostelName));

                var list = new List<StudentSummary>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new StudentSummary
                    {
                        Id                  = reader.GetInt32(reader.GetOrdinal("Id")),
                        FullName            = reader.GetString(reader.GetOrdinal("FullName")),
                        RegistrationNumber  = reader.GetString(reader.GetOrdinal("StudentId")),
                        Email               = reader.GetString(reader.GetOrdinal("Email")),
                        HostelName          = reader.GetString(reader.GetOrdinal("HostelName")),
                        RoomNumber          = reader.GetString(reader.GetOrdinal("RoomNumber")),
                        CreatedAt           = ParseUtcDate(reader.GetString(reader.GetOrdinal("CreatedAt"))),
                        TotalComplaints     = reader.GetInt32(reader.GetOrdinal("TotalComplaints")),
                        ActiveComplaints    = reader.GetInt32(reader.GetOrdinal("ActiveComplaints")),
                        EmergencyComplaints = reader.GetInt32(reader.GetOrdinal("EmergencyComplaints"))
                    });
                }
                return list;
            }
        }

        public void UpdateUserProfile(int userId, string fullName, string roomNumber, string? newPasswordHash = null)
        {
            if (_isRemoteMode) { RemoteCallVoid(nameof(UpdateUserProfile), userId, fullName, roomNumber, newPasswordHash); return; }
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection!.BeginTransaction();

                using (var upd = _connection.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = newPasswordHash is null
                        ? "UPDATE Users SET FullName = @name, RoomNumber = @room WHERE Id = @id;"
                        : "UPDATE Users SET FullName = @name, RoomNumber = @room, PasswordHash = @hash WHERE Id = @id;";
                    upd.Parameters.AddWithValue("@name", fullName);
                    upd.Parameters.AddWithValue("@room", roomNumber);
                    upd.Parameters.AddWithValue("@id", userId);
                    if (newPasswordHash is not null)
                        upd.Parameters.AddWithValue("@hash", newPasswordHash);
                    upd.ExecuteNonQuery();
                }

                using (var syncComp = _connection.CreateCommand())
                {
                    syncComp.Transaction = tx;
                    syncComp.CommandText = "UPDATE Complaints SET AssignedToName = @name WHERE AssignedToId = @id;";
                    syncComp.Parameters.AddWithValue("@name", fullName);
                    syncComp.Parameters.AddWithValue("@id", userId);
                    syncComp.ExecuteNonQuery();
                }

                using (var syncRem = _connection.CreateCommand())
                {
                    syncRem.Transaction = tx;
                    syncRem.CommandText = "UPDATE ComplaintRemarks SET AuthorName = @name WHERE AuthorId = @id;";
                    syncRem.Parameters.AddWithValue("@name", fullName);
                    syncRem.Parameters.AddWithValue("@id", userId);
                    syncRem.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void InsertRemarkInternal(
            SqliteTransaction tx,
            int complaintId,
            int authorId,
            string authorName,
            string authorRole,
            string remark,
            ComplaintStatus? statusSnapshot)
        {
            using var cmd = tx.Connection!.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO ComplaintRemarks (ComplaintId, AuthorId, AuthorName, AuthorRole, Remark, StatusSnapshot, CreatedAt)
                VALUES (@cid, @aid, @aname, @arole, @remark, @status, @created);";
            cmd.Parameters.AddWithValue("@cid", complaintId);
            cmd.Parameters.AddWithValue("@aid", authorId);
            cmd.Parameters.AddWithValue("@aname", authorName);
            cmd.Parameters.AddWithValue("@arole", authorRole);
            cmd.Parameters.AddWithValue("@remark", remark);
            cmd.Parameters.AddWithValue("@status", statusSnapshot.HasValue ? (int)statusSnapshot.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@created", DateTime.UtcNow.ToString("o"));
            cmd.ExecuteNonQuery();
        }

        public string GenerateComplaintNumber()
        {
            if (_isRemoteMode) return RemoteCall<string>(nameof(GenerateComplaintNumber));
            lock (_lock)
            {
                EnsureConnectionOpen();
                long maxId = (long)(ExecuteScalar("SELECT IFNULL(MAX(Id), 0) FROM Complaints;") ?? 0L);
                return $"HC-{AppSettings.ComplaintNumberBase + maxId + 1}";
            }
        }

        private static User MapUser(SqliteDataReader r)
        {
            DateTime createdAt = DateTime.UtcNow;
            int createdOrd = -1;
            try { createdOrd = r.GetOrdinal("CreatedAt"); } catch { }
            if (createdOrd >= 0 && !r.IsDBNull(createdOrd))
                createdAt = ParseUtcDate(r.GetString(createdOrd));

            return new User
            {
                Id           = r.GetInt32(r.GetOrdinal("Id")),
                FullName     = r.GetString(r.GetOrdinal("FullName")),
                Email        = r.GetString(r.GetOrdinal("Email")),
                StudentId    = r.GetString(r.GetOrdinal("StudentId")),
                PasswordHash = r.GetString(r.GetOrdinal("PasswordHash")),
                HostelName   = r.GetString(r.GetOrdinal("HostelName")),
                RoomNumber   = r.GetString(r.GetOrdinal("RoomNumber")),
                Role         = (UserRole)r.GetInt32(r.GetOrdinal("Role")),
                CreatedAt    = createdAt,
                IsActive     = r.GetInt32(r.GetOrdinal("IsActive")) == 1
            };
        }

        private static ComplaintRemark MapComplaintRemark(SqliteDataReader r)
        {
            int statusOrd = r.GetOrdinal("StatusSnapshot");
            ComplaintStatus? statusSnapshot = r.IsDBNull(statusOrd)
                ? null
                : (ComplaintStatus)r.GetInt32(statusOrd);

            return new ComplaintRemark
            {
                Id             = r.GetInt32(r.GetOrdinal("Id")),
                ComplaintId    = r.GetInt32(r.GetOrdinal("ComplaintId")),
                AuthorId       = r.GetInt32(r.GetOrdinal("AuthorId")),
                AuthorName     = r.GetString(r.GetOrdinal("AuthorName")),
                AuthorRole     = r.GetString(r.GetOrdinal("AuthorRole")),
                Remark         = r.GetString(r.GetOrdinal("Remark")),
                StatusSnapshot = statusSnapshot,
                CreatedAt      = ParseUtcDate(r.GetString(r.GetOrdinal("CreatedAt")))
            };
        }

        private static DateTime ParseUtcDate(string raw)
        {
            if (DateTime.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var dt))
            {
                return dt;
            }
            return DateTime.UtcNow;
        }

        private static Complaint MapComplaint(SqliteDataReader r)
        {
            int imgDataOrd = -1;
            try { imgDataOrd = r.GetOrdinal("ImageData"); } catch { }

            byte[]? imgData = null;
            if (imgDataOrd >= 0 && !r.IsDBNull(imgDataOrd))
            {
                imgData = (byte[])r.GetValue(imgDataOrd);
            }

            int assignedIdOrd   = -1;
            int assignedNameOrd = -1;
            try { assignedIdOrd   = r.GetOrdinal("AssignedToId"); } catch { }
            try { assignedNameOrd = r.GetOrdinal("AssignedToName"); } catch { }

            int? assignedToId = (assignedIdOrd >= 0 && !r.IsDBNull(assignedIdOrd))
                ? r.GetInt32(assignedIdOrd)
                : null;
            string assignedToName = (assignedNameOrd >= 0 && !r.IsDBNull(assignedNameOrd))
                ? r.GetString(assignedNameOrd)
                : "";

            int updatedOrd = -1;
            try { updatedOrd = r.GetOrdinal("UpdatedAt"); } catch { }
            DateTime? updatedAt = (updatedOrd >= 0 && !r.IsDBNull(updatedOrd))
                ? ParseUtcDate(r.GetString(updatedOrd))
                : null;

            return new Complaint
            {
                Id              = r.GetInt32(r.GetOrdinal("Id")),
                ComplaintNumber = r.GetString(r.GetOrdinal("ComplaintNumber")),
                Title           = r.GetString(r.GetOrdinal("Title")),
                Description     = r.IsDBNull(r.GetOrdinal("Description"))  ? "" : r.GetString(r.GetOrdinal("Description")),
                Category        = r.GetString(r.GetOrdinal("Category")),
                HostelName      = r.GetString(r.GetOrdinal("HostelName")),
                FloorName       = r.IsDBNull(r.GetOrdinal("FloorName"))     ? "" : r.GetString(r.GetOrdinal("FloorName")),
                RoomNumber      = r.GetString(r.GetOrdinal("RoomNumber")),
                Urgency         = (UrgencyLevel)r.GetInt32(r.GetOrdinal("Urgency")),
                DuplicateCount  = r.GetInt32(r.GetOrdinal("DuplicateCount")),
                Status          = (ComplaintStatus)r.GetInt32(r.GetOrdinal("Status")),
                StudentId       = r.GetInt32(r.GetOrdinal("StudentId")),
                StudentName     = r.IsDBNull(r.GetOrdinal("StudentName"))   ? "" : r.GetString(r.GetOrdinal("StudentName")),
                AssignedToId    = assignedToId,
                AssignedToName  = assignedToName,
                ImagePath       = r.IsDBNull(r.GetOrdinal("ImagePath"))     ? null : r.GetString(r.GetOrdinal("ImagePath")),
                ImageData       = imgData,
                CreatedAt       = ParseUtcDate(r.GetString(r.GetOrdinal("CreatedAt"))),
                UpdatedAt       = updatedAt
            };
        }

        private void ExecuteNonQuery(string sql, params SqliteParameter[] parameters)
        {
            using var cmd = CreateCommand(sql, parameters);
            cmd.ExecuteNonQuery();
        }

        private object? ExecuteScalar(string sql, params SqliteParameter[] parameters)
        {
            using var cmd = CreateCommand(sql, parameters);
            return cmd.ExecuteScalar();
        }

        private SqliteCommand CreateCommand(string sql, params SqliteParameter[] parameters)
        {
            var cmd = _connection!.CreateCommand();
            cmd.CommandText = sql;
            foreach (var p in parameters) cmd.Parameters.Add(p);
            return cmd;
        }

        public void Dispose()
        {
            if (_disposed) return;
            lock (_lock)
            {
                if (_connection is not null)
                {
                    _connection.Close();
                    _connection.Dispose();
                }
                _disposed = true;
            }
            GC.SuppressFinalize(this);
        }
    }
}
