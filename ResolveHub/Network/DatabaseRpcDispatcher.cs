using System;
using System.IO;
using System.Text.Json;
using ResolveHub.Core.Models;
using ResolveHub.Data;

namespace ResolveHub.Network
{
    internal sealed record RpcInvocation(string Method, JsonElement[] Args);

    internal static class DatabaseRpcDispatcher
    {
        public static TcpResponse Execute(DatabaseService db, JsonElement? payload)
        {
            if (!payload.HasValue)
                return new TcpResponse(false, "Missing RPC payload.");

            RpcInvocation? call;
            try
            {
                call = payload.Value.Deserialize<RpcInvocation>(LocalTcpClient.JsonOptions);
            }
            catch (Exception ex)
            {
                return new TcpResponse(false, $"Malformed RPC payload: {ex.Message}");
            }

            if (call is null || string.IsNullOrWhiteSpace(call.Method))
                return new TcpResponse(false, "Missing RPC method name.");

            try
            {
                object? result = Dispatch(db, call.Method, call.Args ?? []);
                if (result is null)
                    return new TcpResponse(true, "OK", null);

                string json = JsonSerializer.Serialize(result, LocalTcpClient.JsonOptions);
                JsonElement el = JsonDocument.Parse(json).RootElement;
                return new TcpResponse(true, "OK", el);
            }
            catch (Exception ex)
            {
                return new TcpResponse(false, ex.Message);
            }
        }

        private static T Arg<T>(JsonElement[] args, int index)
        {
            if (index >= args.Length)
                throw new ArgumentException($"Missing RPC argument at index {index}.");
            if (args[index].ValueKind == JsonValueKind.Null)
                return default!;
            return args[index].Deserialize<T>(LocalTcpClient.JsonOptions)!;
        }

        private static object? Dispatch(DatabaseService db, string method, JsonElement[] a)
        {
            switch (method)
            {
                case nameof(DatabaseService.CreateUser):
                    return db.CreateUser(Arg<User>(a, 0));

                case nameof(DatabaseService.FindUserByEmail):
                    return db.FindUserByEmail(Arg<string>(a, 0));

                case nameof(DatabaseService.EmailExists):
                    return db.EmailExists(Arg<string>(a, 0));

                case nameof(DatabaseService.StudentIdExists):
                    return db.StudentIdExists(Arg<string>(a, 0));

                case nameof(DatabaseService.GetUserCountByRole):
                    return db.GetUserCountByRole(Arg<UserRole>(a, 0));

                case nameof(DatabaseService.HostelHasActiveAdmin):
                    return db.HostelHasActiveAdmin(Arg<string>(a, 0));

                case nameof(DatabaseService.GetAllUsers):
                    return db.GetAllUsers(Arg<bool>(a, 0));

                case nameof(DatabaseService.GetUserById):
                    return db.GetUserById(Arg<int>(a, 0));

                case nameof(DatabaseService.EmailExistsForOtherUser):
                    return db.EmailExistsForOtherUser(Arg<string>(a, 0), Arg<int>(a, 1));

                case nameof(DatabaseService.AdminUpdateUser):
                    db.AdminUpdateUser(Arg<int>(a, 0), Arg<string>(a, 1), Arg<string>(a, 2), Arg<string>(a, 3), Arg<string?>(a, 4));
                    return null;

                case nameof(DatabaseService.GetAllAuthoritySummaries):
                    return db.GetAllAuthoritySummaries();

                case nameof(DatabaseService.GetAllActiveAuthorities):
                    return db.GetAllActiveAuthorities();

                case nameof(DatabaseService.HostelHasActiveSeniorWarden):
                    return db.HostelHasActiveSeniorWarden(Arg<string>(a, 0));

                case nameof(DatabaseService.GetAllStaffForHostel):
                    return db.GetAllStaffForHostel(Arg<string>(a, 0), Arg<bool>(a, 1));

                case nameof(DatabaseService.GetStaffWorkloadSummaries):
                    return db.GetStaffWorkloadSummaries(Arg<string>(a, 0));

                case nameof(DatabaseService.SetUserActiveStatus):
                    db.SetUserActiveStatus(Arg<int>(a, 0), Arg<bool>(a, 1));
                    return null;

                case nameof(DatabaseService.HostelHasActiveResidentTutor):
                    return db.HostelHasActiveResidentTutor(Arg<string>(a, 0));

                case nameof(DatabaseService.GetFloorIncharges):
                    return db.GetFloorIncharges();

                case nameof(DatabaseService.FloorHasActiveIncharge):
                    return db.FloorHasActiveIncharge(Arg<string>(a, 0));

                case nameof(DatabaseService.DeactivateUser):
                    db.DeactivateUser(Arg<int>(a, 0));
                    return null;

                case nameof(DatabaseService.CreateComplaint):
                    return db.CreateComplaint(Arg<Complaint>(a, 0));

                case nameof(DatabaseService.MergeComplaintReport):
                    return db.MergeComplaintReport(Arg<int>(a, 0), Arg<int>(a, 1));

                case nameof(DatabaseService.GetSupportedComplaintIds):
                    return db.GetSupportedComplaintIds(Arg<int>(a, 0));

                case nameof(DatabaseService.IncrementDuplicateCount):
                    db.IncrementDuplicateCount(Arg<int>(a, 0));
                    return null;

                case nameof(DatabaseService.UpdateComplaintStatus):
                    db.UpdateComplaintStatus(Arg<int>(a, 0), Arg<ComplaintStatus>(a, 1));
                    return null;

                case nameof(DatabaseService.GetComplaintsByStudent):
                    return db.GetComplaintsByStudent(Arg<int>(a, 0));

                case nameof(DatabaseService.GetAllComplaints):
                    return db.GetAllComplaints();

                case nameof(DatabaseService.GetComplaintsForHostel):
                    return db.GetComplaintsForHostel(Arg<string>(a, 0));

                case nameof(DatabaseService.AssignComplaintToUser):
                    db.AssignComplaintToUser(
                        Arg<int>(a, 0), Arg<int>(a, 1), Arg<string>(a, 2), Arg<string>(a, 3),
                        Arg<int>(a, 4), Arg<string>(a, 5), Arg<string>(a, 6), Arg<string?>(a, 7));
                    return null;

                case nameof(DatabaseService.UpdateComplaintUrgency):
                    db.UpdateComplaintUrgency(
                        Arg<int>(a, 0), Arg<UrgencyLevel>(a, 1), Arg<int>(a, 2),
                        Arg<string>(a, 3), Arg<string>(a, 4), Arg<string?>(a, 5));
                    return null;

                case nameof(DatabaseService.UpdateComplaintWithRemark):
                    db.UpdateComplaintWithRemark(
                        Arg<int>(a, 0), Arg<ComplaintStatus>(a, 1), Arg<int>(a, 2),
                        Arg<string>(a, 3), Arg<string>(a, 4), Arg<string?>(a, 5), Arg<bool>(a, 6));
                    return null;

                case nameof(DatabaseService.AddComplaintRemark):
                    db.AddComplaintRemark(
                        Arg<int>(a, 0), Arg<int>(a, 1), Arg<string>(a, 2),
                        Arg<string>(a, 3), Arg<string>(a, 4), Arg<ComplaintStatus?>(a, 5));
                    return null;

                case nameof(DatabaseService.GetComplaintRemarks):
                    return db.GetComplaintRemarks(Arg<int>(a, 0));

                case nameof(DatabaseService.DeleteComplaint):
                    db.DeleteComplaint(Arg<int>(a, 0));
                    return null;

                case nameof(DatabaseService.GetAllComplaintRemarks):
                    return db.GetAllComplaintRemarks();

                case nameof(DatabaseService.LogSystemAudit):
                    db.LogSystemAudit(
                        Arg<int?>(a, 0), Arg<string>(a, 1), Arg<string>(a, 2),
                        Arg<string>(a, 3), Arg<string>(a, 4), Arg<string>(a, 5));
                    return null;

                case nameof(DatabaseService.GetSystemAuditLogs):
                    return db.GetSystemAuditLogs(Arg<int>(a, 0));

                case nameof(DatabaseService.GetNetworkDevices):
                    return db.GetNetworkDevices();

                case nameof(DatabaseService.UpsertNetworkDevice):
                    return db.UpsertNetworkDevice(Arg<NetworkDevice>(a, 0));

                case nameof(DatabaseService.UpdateNetworkDevicePing):
                    db.UpdateNetworkDevicePing(Arg<int>(a, 0), Arg<double?>(a, 1), Arg<int>(a, 2), Arg<string>(a, 3));
                    return null;

                case nameof(DatabaseService.DeleteNetworkDevice):
                    db.DeleteNetworkDevice(Arg<int>(a, 0));
                    return null;

                case nameof(DatabaseService.GetDatabaseStats):
                    return db.GetDatabaseStats();

                case "GetDatabaseBackupBytes":
                {
                    string tempFile = Path.Combine(Path.GetTempPath(), $"rh_backup_{Guid.NewGuid():N}.db");
                    try
                    {
                        db.BackupDatabase(tempFile);
                        return File.ReadAllBytes(tempFile);
                    }
                    finally
                    {
                        try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                    }
                }

                case nameof(DatabaseService.OptimizeDatabase):
                    db.OptimizeDatabase();
                    return null;

                case nameof(DatabaseService.GetOrphanedUploadFiles):
                    return db.GetOrphanedUploadFiles();

                case nameof(DatabaseService.DeleteOrphanedUploadFiles):
                    return db.DeleteOrphanedUploadFiles();

                case nameof(DatabaseService.GetAllComplaintRemarksForHostel):
                    return db.GetAllComplaintRemarksForHostel(Arg<string>(a, 0));

                case nameof(DatabaseService.GetAllStudentsInHostel):
                    return db.GetAllStudentsInHostel(Arg<string>(a, 0));

                case nameof(DatabaseService.GetStudentsForHostelComplaints):
                    return db.GetStudentsForHostelComplaints(Arg<string>(a, 0));

                case nameof(DatabaseService.UpdateUserProfile):
                    db.UpdateUserProfile(Arg<int>(a, 0), Arg<string>(a, 1), Arg<string>(a, 2), Arg<string?>(a, 3));
                    return null;

                case nameof(DatabaseService.GenerateComplaintNumber):
                    return db.GenerateComplaintNumber();

                default:
                    throw new NotSupportedException($"Unsupported RPC method: {method}");
            }
        }
    }
}
