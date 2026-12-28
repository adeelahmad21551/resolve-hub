using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using ResolveHub.Config;
using ResolveHub.Core.Models;
using ResolveHub.Core.Security;
using ResolveHub.Data;
using ResolveHub.UI.Theme;

namespace ResolveHub.UI.Forms
{
    public sealed class RegisterForm : Form
    {
        public event Action<User>? RegistrationSucceeded;

        private readonly DatabaseService _db;

        private ComboBox _cmbRole      = null!;
        private Label    _lblIdCaption = null!;
        private Label    _lblEmailHint = null!;
        private Label    _lblRoomCap   = null!;
        private TextBox  _txtFullName  = null!;
        private TextBox  _txtStudentId = null!;
        private TextBox  _txtEmail     = null!;
        private TextBox  _txtPassword  = null!;
        private TextBox  _txtConfirm   = null!;
        private TextBox  _txtHostel    = null!;
        private TextBox  _txtRoom      = null!;
        private ComboBox _cmbFloor     = null!;
        private Button   _btnRegister  = null!;
        private Label    _lblError     = null!;

        public RegisterForm(DatabaseService db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text            = "Resolve Hub — Register";
            Size            = new Size(560, 740);
            MinimumSize     = new Size(500, 660);
            StartPosition   = FormStartPosition.CenterParent;
            BackColor       = AppTheme.Background;
            FormBorderStyle = FormBorderStyle.Sizable;
            DoubleBuffered  = true;

            var scroll = new Panel
            {
                Dock        = DockStyle.Fill,
                AutoScroll  = true,
                Padding     = new Padding(AppTheme.SpaceXL)
            };
            Controls.Add(scroll);

            var layout = new TableLayoutPanel
            {
                Dock         = DockStyle.Top,
                ColumnCount  = 1,
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            scroll.Controls.Add(layout);

            layout.Controls.Add(HeadingLabel("Create Account"));
            layout.Controls.Add(SubLabel($"Register for {AppSettings.HostelName} grievance portal"));
            layout.Controls.Add(Spacer(AppTheme.SpaceMD));

            layout.Controls.Add(AppTheme.FieldLabel("Account Type *"));
            _cmbRole = new ComboBox
            {
                Dock          = DockStyle.Fill,
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Surface,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbRole.Items.AddRange(["Student", "Floor Incharge", "Resident Tutor (RT)", "Senior Warden", "Admin"]);
            _cmbRole.SelectedIndex = 0;
            _cmbRole.SelectedIndexChanged += (_, _) => UpdateRoleFields();
            layout.Controls.Add(_cmbRole);
            layout.Controls.Add(Spacer(AppTheme.SpaceSM));

            layout.Controls.Add(AppTheme.FieldLabel("Full Name *"));
            _txtFullName = StyledInput("e.g. Adeel Ahmad");
            layout.Controls.Add(_txtFullName);
            layout.Controls.Add(Spacer(AppTheme.SpaceSM));

            _lblIdCaption = AppTheme.FieldLabel("Student ID *");
            layout.Controls.Add(_lblIdCaption);
            _txtStudentId = StyledInput("2024-CS-042");
            layout.Controls.Add(_txtStudentId);
            layout.Controls.Add(Spacer(AppTheme.SpaceSM));

            int minYear = DateTime.Now.Year - AppSettings.MaxStudentAgeYears;
            _lblEmailHint = AppTheme.FieldLabel($"UET Email * (must start with year {minYear}–{DateTime.Now.Year})");
            layout.Controls.Add(_lblEmailHint);
            _txtEmail = StyledInput($"{DateTime.Now.Year}cs042@uet.edu.pk");
            layout.Controls.Add(_txtEmail);
            layout.Controls.Add(Spacer(AppTheme.SpaceSM));

            layout.Controls.Add(AppTheme.FieldLabel("Hostel (Single Hostel System)"));
            _txtHostel = StyledInput(AppSettings.HostelName);
            _txtHostel.Text      = AppSettings.HostelName;
            _txtHostel.ReadOnly  = true;
            _txtHostel.BackColor = ColorTranslator.FromHtml("#E9EFEA");
            layout.Controls.Add(_txtHostel);
            layout.Controls.Add(Spacer(AppTheme.SpaceSM));

            _lblRoomCap = AppTheme.FieldLabel("Room Number *");
            layout.Controls.Add(_lblRoomCap);
            _txtRoom = StyledInput("e.g. 204");
            layout.Controls.Add(_txtRoom);

            _cmbFloor = new ComboBox
            {
                Dock          = DockStyle.Fill,
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Surface,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Visible       = false
            };
            _cmbFloor.Items.AddRange(AppSettings.Floors);
            _cmbFloor.SelectedIndex = 0;
            layout.Controls.Add(_cmbFloor);
            layout.Controls.Add(Spacer(AppTheme.SpaceSM));

            layout.Controls.Add(AppTheme.FieldLabel("Password *"));
            _txtPassword = StyledInput("Min 8 characters");
            _txtPassword.UseSystemPasswordChar = true;
            layout.Controls.Add(_txtPassword);
            layout.Controls.Add(Spacer(AppTheme.SpaceSM));

            layout.Controls.Add(AppTheme.FieldLabel("Confirm Password *"));
            _txtConfirm = StyledInput("Re-enter password");
            _txtConfirm.UseSystemPasswordChar = true;
            layout.Controls.Add(_txtConfirm);
            layout.Controls.Add(Spacer(AppTheme.SpaceMD));

            _lblError = new Label
            {
                Text      = "",
                Font      = AppTheme.FontBodySmall,
                ForeColor = AppTheme.Danger,
                Dock      = DockStyle.Fill,
                AutoSize  = false,
                Height    = 44,
                TextAlign = ContentAlignment.MiddleLeft
            };
            layout.Controls.Add(_lblError);

            _btnRegister = AppTheme.PrimaryButton("Create Account");
            _btnRegister.Dock   = DockStyle.Fill;
            _btnRegister.Height = AppTheme.ButtonHeight;
            _btnRegister.Click += BtnRegister_ClickAsync;
            layout.Controls.Add(_btnRegister);
            layout.Controls.Add(Spacer(AppTheme.SpaceMD));

            foreach (Control c in layout.Controls)
            {
                if (c is not Label { Height: <= 20 })
                    c.Dock = DockStyle.Fill;
            }
        }

        private void UpdateRoleFields()
        {
            int roleIndex = _cmbRole.SelectedIndex;
            int minYear = DateTime.Now.Year - AppSettings.MaxStudentAgeYears;

            if (roleIndex == 1)
            {
                _lblIdCaption.Text            = "Staff / Incharge ID *";
                _txtStudentId.PlaceholderText = "FI-01";
                _lblEmailHint.Text            = $"UET Email * (must end with {AppSettings.InstitutionEmailDomain})";
                _txtEmail.PlaceholderText     = "incharge1@uet.edu.pk";
                _lblRoomCap.Text              = $"Assigned Floor * (Max {AppSettings.MaxFloorIncharges} Incharges)";
                _txtRoom.Visible              = false;
                _cmbFloor.Visible             = true;
            }
            else if (roleIndex == 2)
            {
                _lblIdCaption.Text            = "Staff / RT ID *";
                _txtStudentId.PlaceholderText = "RT-01";
                _lblEmailHint.Text            = $"UET Email * (must end with {AppSettings.InstitutionEmailDomain})";
                _txtEmail.PlaceholderText     = "rt@uet.edu.pk";
                _lblRoomCap.Text              = $"Office / Quarter * (Max {AppSettings.MaxResidentTutors} RT for {AppSettings.HostelName})";
                _cmbFloor.Visible             = false;
                _txtRoom.Visible              = true;
                _txtRoom.PlaceholderText      = "e.g. RT-Office";
            }
            else if (roleIndex == 3)
            {
                _lblIdCaption.Text            = "Staff / Warden ID *";
                _txtStudentId.PlaceholderText = "SW-01";
                _lblEmailHint.Text            = $"UET Email * (must end with {AppSettings.InstitutionEmailDomain})";
                _txtEmail.PlaceholderText     = "warden@uet.edu.pk";
                _lblRoomCap.Text              = $"Office / Quarter * (Max {AppSettings.MaxSeniorWardens} Senior Warden for {AppSettings.HostelName})";
                _cmbFloor.Visible             = false;
                _txtRoom.Visible              = true;
                _txtRoom.PlaceholderText      = "e.g. SW-Office";
            }
            else if (roleIndex == 4)
            {
                _lblIdCaption.Text            = "Admin ID *";
                _txtStudentId.PlaceholderText = "ADM-01";
                _lblEmailHint.Text            = $"UET Email * (must end with {AppSettings.InstitutionEmailDomain})";
                _txtEmail.PlaceholderText     = "admin@uet.edu.pk";
                _lblRoomCap.Text              = $"Office / Desk * (Max {AppSettings.MaxAdmins} Admin)";
                _cmbFloor.Visible             = false;
                _txtRoom.Visible              = true;
                _txtRoom.PlaceholderText      = "e.g. Admin-Office";
            }
            else
            {
                _lblIdCaption.Text            = "Student ID *";
                _txtStudentId.PlaceholderText = "2024-CS-042";
                _lblEmailHint.Text            = $"UET Email * (must start with year {minYear}–{DateTime.Now.Year})";
                _txtEmail.PlaceholderText     = $"{DateTime.Now.Year}cs042@uet.edu.pk";
                _lblRoomCap.Text              = "Room Number *";
                _cmbFloor.Visible             = false;
                _txtRoom.Visible              = true;
                _txtRoom.PlaceholderText      = "e.g. 204";
            }
        }

        private async void BtnRegister_ClickAsync(object? sender, EventArgs e)
        {
            _lblError.Text       = "";
            _btnRegister.Enabled = false;
            _btnRegister.Text    = "Creating account…";

            try
            {
                var role = _cmbRole.SelectedIndex switch
                {
                    1 => UserRole.FloorIncharge,
                    2 => UserRole.ResidentTutor,
                    3 => UserRole.SeniorWarden,
                    4 => UserRole.Admin,
                    _ => UserRole.Student
                };
                bool isIncharge  = role == UserRole.FloorIncharge;
                string fullName  = _txtFullName.Text.Trim();
                string studentId = _txtStudentId.Text.Trim();
                string email     = _txtEmail.Text.Trim().ToLowerInvariant();
                string hostel    = AppSettings.HostelName;
                string room      = isIncharge
                    ? (_cmbFloor.SelectedItem?.ToString() ?? "Floor 1")
                    : _txtRoom.Text.Trim();
                string password  = _txtPassword.Text;
                string confirm   = _txtConfirm.Text;

                if (string.IsNullOrWhiteSpace(fullName) ||
                    string.IsNullOrWhiteSpace(studentId) ||
                    string.IsNullOrWhiteSpace(email) ||
                    string.IsNullOrWhiteSpace(password) ||
                    (!isIncharge && string.IsNullOrWhiteSpace(room)))
                {
                    ShowError("Please fill in all required fields (marked with *).");
                    return;
                }

                if (password.Length < 8)
                {
                    ShowError("Password must be at least 8 characters.");
                    return;
                }

                if (password != confirm)
                {
                    ShowError("Passwords do not match.");
                    return;
                }

                if (!email.EndsWith(AppSettings.InstitutionEmailDomain, StringComparison.OrdinalIgnoreCase))
                {
                    ShowError($"Email must be a UET address ending in {AppSettings.InstitutionEmailDomain}.");
                    return;
                }

                if (role == UserRole.Student)
                {
                    string localPart = email[..^AppSettings.InstitutionEmailDomain.Length];
                    var match = Regex.Match(localPart, @"^(\d{4})([a-z0-9._-]+)$");
                    if (!match.Success)
                    {
                        ShowError("Student email must start with a 4-digit year (e.g. 2024cs042@uet.edu.pk).");
                        return;
                    }

                    int admissionYear = int.Parse(match.Groups[1].Value);
                    int currentYear   = DateTime.Now.Year;

                    if (admissionYear > currentYear)
                    {
                        ShowError($"Admission year ({admissionYear}) cannot be in the future.");
                        return;
                    }

                    if (currentYear - admissionYear > AppSettings.MaxStudentAgeYears)
                    {
                        ShowError($"Students admitted more than {AppSettings.MaxStudentAgeYears} years ago (before {currentYear - AppSettings.MaxStudentAgeYears}) cannot register.");
                        return;
                    }
                }
                else if (role == UserRole.FloorIncharge)
                {
                    int inchargeCount = await Task.Run(() => _db.GetFloorInchargeCount());
                    if (inchargeCount >= AppSettings.MaxFloorIncharges)
                    {
                        ShowError($"Maximum limit of {AppSettings.MaxFloorIncharges} Floor Incharges reached for {AppSettings.HostelName}.");
                        return;
                    }

                    bool floorTaken = await Task.Run(() => _db.FloorHasActiveIncharge(room));
                    if (floorTaken)
                    {
                        ShowError($"{room} already has a registered Floor Incharge.");
                        return;
                    }
                }
                else if (role == UserRole.ResidentTutor)
                {
                    bool rtExists = await Task.Run(() => _db.HostelHasActiveResidentTutor(hostel));
                    int  rtCount  = await Task.Run(() => _db.GetResidentTutorCount());
                    if (rtExists || rtCount >= AppSettings.MaxResidentTutors)
                    {
                        ShowError($"Maximum limit of {AppSettings.MaxResidentTutors} Resident Tutor reached for {AppSettings.HostelName}.");
                        return;
                    }
                }
                else if (role == UserRole.SeniorWarden)
                {
                    bool swExists = await Task.Run(() => _db.HostelHasActiveSeniorWarden(hostel));
                    int  swCount  = await Task.Run(() => _db.GetSeniorWardenCount());
                    if (swExists || swCount >= AppSettings.MaxSeniorWardens)
                    {
                        ShowError($"Maximum limit of {AppSettings.MaxSeniorWardens} Senior Warden reached for {AppSettings.HostelName}.");
                        return;
                    }
                }
                else if (role == UserRole.Admin)
                {
                    bool adminExists = await Task.Run(() => _db.HostelHasActiveAdmin(hostel));
                    int  adminCount  = await Task.Run(() => _db.GetAdminCount());
                    if (adminExists || adminCount >= AppSettings.MaxAdmins)
                    {
                        ShowError($"Maximum limit of {AppSettings.MaxAdmins} Admin account reached.");
                        return;
                    }
                }

                bool emailExists     = await Task.Run(() => _db.EmailExists(email));
                bool studentIdExists = await Task.Run(() => _db.StudentIdExists(studentId));

                if (emailExists)
                {
                    ShowError("An account with this email already exists.");
                    return;
                }

                if (studentIdExists)
                {
                    ShowError(role switch
                    {
                        UserRole.FloorIncharge => "This Staff / Incharge ID is already registered.",
                        UserRole.ResidentTutor => "This Staff / RT ID is already registered.",
                        UserRole.SeniorWarden  => "This Staff / Warden ID is already registered.",
                        UserRole.Admin         => "This Admin ID is already registered.",
                        _                      => "This Student ID is already registered."
                    });
                    return;
                }

                string hash = await Task.Run(() => SecureHasher.Hash(password));

                var user = new User
                {
                    FullName     = fullName,
                    StudentId    = studentId,
                    Email        = email,
                    PasswordHash = hash,
                    HostelName   = hostel,
                    RoomNumber   = room,
                    Role         = role
                };

                int newId = await Task.Run(() => _db.CreateUser(user));
                user.Id   = newId;

                RegistrationSucceeded?.Invoke(user);

                MessageBox.Show(
                    $"Account created successfully!\nYou can now sign in with:\n{email}",
                    "Registration Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                Close();
            }
            catch (Exception ex)
            {
                ShowError($"Registration failed: {ex.Message}");
            }
            finally
            {
                _btnRegister.Enabled = true;
                _btnRegister.Text    = "Create Account";
            }
        }

        private void ShowError(string msg) => _lblError.Text = msg;

        private static Label HeadingLabel(string text) => new()
        {
            Text      = text,
            Font      = AppTheme.FontHeading2,
            ForeColor = AppTheme.TextDark,
            AutoSize  = true,
            Margin    = new Padding(0, 0, 0, AppTheme.SpaceXS)
        };

        private static Label SubLabel(string text) => new()
        {
            Text      = text,
            Font      = AppTheme.FontBody,
            ForeColor = AppTheme.TextMedium,
            AutoSize  = true
        };

        private static Panel Spacer(int height) => new()
        {
            Height    = height,
            Dock      = DockStyle.Fill,
            BackColor = Color.Transparent
        };

        private static TextBox StyledInput(string placeholder) => new()
        {
            Font            = AppTheme.FontBody,
            BackColor       = AppTheme.Background,
            ForeColor       = AppTheme.TextDark,
            BorderStyle     = BorderStyle.FixedSingle,
            Height          = AppTheme.InputHeight,
            PlaceholderText = placeholder
        };
    }
}
