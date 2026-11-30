using System;
using System.Collections.Generic;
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

        public DatabaseService()
        {
            string dbPath = AppSettings.DatabasePath;
            Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
            Directory.CreateDirectory(AppSettings.UploadsDirectory);

            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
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
                        ImagePath       TEXT,
                        ImageData       BLOB,
                        CreatedAt       TEXT    NOT NULL DEFAULT (datetime('now')),
                        UpdatedAt       TEXT
                    );

                    CREATE INDEX IF NOT EXISTS idx_complaints_student ON Complaints(StudentId);
                    CREATE INDEX IF NOT EXISTS idx_complaints_status  ON Complaints(Status);
                ");

                try
                {
                    ExecuteNonQuery("ALTER TABLE Complaints ADD COLUMN ImageData BLOB;");
                }
                catch
                {
                }
            }
        }

        public int CreateUser(User user)
        {
            lock (_lock)
            {
                EnsureConnectionOpen();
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

        public int CreateComplaint(Complaint complaint)
        {
            lock (_lock)
            {
                EnsureConnectionOpen();
                ExecuteNonQuery(@"
                    INSERT INTO Complaints
                        (ComplaintNumber, Title, Description, Category, HostelName, FloorName,
                         RoomNumber, Urgency, DuplicateCount, Status, StudentId, StudentName, ImagePath, ImageData, CreatedAt)
                    VALUES
                        (@num, @title, @desc, @cat, @hostel, @floor,
                         @room, @urg, @dup, @stat, @sid, @sname, @imgpath, @imgdata, @created);",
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
                    new SqliteParameter("@imgpath", (object?)complaint.ImagePath ?? DBNull.Value),
                    new SqliteParameter("@imgdata", (object?)complaint.ImageData ?? DBNull.Value),
                    new SqliteParameter("@created", complaint.CreatedAt.ToString("o")));

                return (int)(long)(ExecuteScalar("SELECT last_insert_rowid();") ?? 0L);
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

        public List<Complaint> GetComplaintsByStudent(int studentId)
        {
            lock (_lock)
            {
                EnsureConnectionOpen();
                using var cmd = CreateCommand(@"
                    SELECT * FROM Complaints
                    WHERE StudentId = @sid
                    ORDER BY CreatedAt DESC;",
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

        public string GenerateComplaintNumber()
        {
            lock (_lock)
            {
                EnsureConnectionOpen();
                long maxId = (long)(ExecuteScalar("SELECT IFNULL(MAX(Id), 0) FROM Complaints;") ?? 0L);
                return $"HC-{AppSettings.ComplaintNumberBase + maxId + 1}";
            }
        }

        private static User MapUser(SqliteDataReader r) => new()
        {
            Id           = r.GetInt32(r.GetOrdinal("Id")),
            FullName     = r.GetString(r.GetOrdinal("FullName")),
            Email        = r.GetString(r.GetOrdinal("Email")),
            StudentId    = r.GetString(r.GetOrdinal("StudentId")),
            PasswordHash = r.GetString(r.GetOrdinal("PasswordHash")),
            HostelName   = r.GetString(r.GetOrdinal("HostelName")),
            RoomNumber   = r.GetString(r.GetOrdinal("RoomNumber")),
            Role         = (UserRole)r.GetInt32(r.GetOrdinal("Role")),
            IsActive     = r.GetInt32(r.GetOrdinal("IsActive")) == 1
        };

        private static Complaint MapComplaint(SqliteDataReader r)
        {
            int imgDataOrd = -1;
            try { imgDataOrd = r.GetOrdinal("ImageData"); } catch { }

            byte[]? imgData = null;
            if (imgDataOrd >= 0 && !r.IsDBNull(imgDataOrd))
            {
                imgData = (byte[])r.GetValue(imgDataOrd);
            }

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
                ImagePath       = r.IsDBNull(r.GetOrdinal("ImagePath"))     ? null : r.GetString(r.GetOrdinal("ImagePath")),
                ImageData       = imgData,
                CreatedAt       = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAt")))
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
