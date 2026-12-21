using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using ResolveHub.Core.Models;
using ResolveHub.Config;

namespace ResolveHub.Data
{
    public class DatabaseService : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly object _lock = new();
        private bool _disposed;

        public DatabaseService(string? dbPath = null)
        {
            string resolvedPath = dbPath ?? AppSettings.DatabasePath;
            Directory.CreateDirectory(Path.GetDirectoryName(resolvedPath)!);
            Directory.CreateDirectory(AppSettings.UploadsDirectory);

            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = resolvedPath,
                Mode       = SqliteOpenMode.ReadWriteCreate,
                Cache      = SqliteCacheMode.Shared
            }.ToString();

            _connection = new SqliteConnection(connectionString);
            _connection.Open();

            RunMigrations();
        }

        private void EnsureConnectionOpen()
        {
            if (_connection.State != System.Data.ConnectionState.Open)
            {
                _connection.Open();
            }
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

                    CREATE INDEX IF NOT EXISTS idx_complaints_student ON Complaints(StudentId);
                    CREATE INDEX IF NOT EXISTS idx_complaints_status  ON Complaints(Status);
                    CREATE INDEX IF NOT EXISTS idx_remarks_complaint  ON ComplaintRemarks(ComplaintId);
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

        public bool HostelHasActiveSeniorWarden(string hostelName)
        {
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
                }

                ExecuteNonQuery(
                    "UPDATE Users SET IsActive = @active WHERE Id = @id;",
                    new SqliteParameter("@active", isActive ? 1 : 0),
                    new SqliteParameter("@id", userId));
            }
        }

        public bool HostelHasActiveResidentTutor(string hostelName)
        {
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

                using var tx = _connection.BeginTransaction();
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
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection.BeginTransaction();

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
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection.BeginTransaction();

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
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection.BeginTransaction();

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

            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection.BeginTransaction();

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

        public List<ComplaintRemark> GetAllComplaintRemarksForHostel(string hostelName)
        {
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
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var tx = _connection.BeginTransaction();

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
            var cmd = _connection.CreateCommand();
            cmd.CommandText = sql;
            foreach (var p in parameters) cmd.Parameters.Add(p);
            return cmd;
        }

        public void Dispose()
        {
            if (_disposed) return;
            lock (_lock)
            {
                _connection.Close();
                _connection.Dispose();
                _disposed = true;
            }
            GC.SuppressFinalize(this);
        }
    }
}
