# 🔥 BFP Fire System Checklist Inspection

**A cross-platform .NET MAUI app for digital fire-safety inspections: checklists, photo evidence, e-signatures, and printable reports.**

![.NET MAUI](https://img.shields.io/badge/.NET-MAUI-512BD4?logo=dotnet&logoColor=white)
![Platforms](https://img.shields.io/badge/platforms-Android%20%7C%20Windows-3DDC84)
![Database](https://img.shields.io/badge/database-SQLite-003B57?logo=sqlite&logoColor=white)
![Auth](https://img.shields.io/badge/auth-Firebase-FFCA28?logo=firebase&logoColor=black)

---

## 📖 Overview

**BFP Fire System Checklist Inspection** helps fire-safety inspectors replace paper forms with a fully digital workflow. Inspectors record establishment details, complete category-specific checklists, attach photo evidence, collect signatures and decisions, and print or export the results, all from an Android device or a Windows PC.

Records are stored locally in SQLite, so inspections can be done **offline** in the field. Internet access is only needed for account email verification, password reset, and sharing exports.

## ✨ Features

| Area | What you can do |
| --- | --- |
| **Inspection dashboard** | Review all records at a glance with live counters for **Drafts**, **Missing signature**, **Awaiting approval**, and **Completed**. Tap a counter to filter, search by owner, business, plate no., form, reference, or status, and switch between *Recent* and *View all*. |
| **Digital checklists** | Fill out category-specific forms using yes/no answers, choices, dates, numbers, and notes, with a progress bar showing completed and missing items. |
| **Photo evidence** | Add and review photos attached to an inspection. |
| **Sign-off workflow** | Capture e-signatures and record the decision (approved or disapproved). |
| **Reports** | View inspection results and print forms to PDF. |
| **Record management** | Save drafts, edit entries, **lock** a finished inspection to prevent further changes, and delete unfinished drafts. |
| **Import / Export** | Select multiple inspections, export them as a `.zip` bundle, and share via Messenger, Gmail, Drive, or Bluetooth. Import a bundle on another device. |
| **Accounts** | Sign up with email verification (Firebase), log in offline with a locally stored hash, "Remember me", show/hide password, and *Forgot password* reset by email. |
| **Settings** | Configure station information and application data settings. |

### Supported inspection categories

- FSIC: New Occupancy
- FSIC: Renewal
- Building Plans
- Construction
- Dwellings
- Gasoline Stations
- LPG Motorcycles
- Other conveyance-related inspections

## 🛠️ Tech Stack

- **Framework:** .NET MAUI (Android and Windows)
- **Language:** C# / XAML
- **Architecture:** MVVM with [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/)
- **Local database:** SQLite via Entity Framework Core (`Microsoft.Data.Sqlite`)
- **Authentication:** Firebase Authentication (REST API) for email verification and password reset
- **Security:** Passwords stored as salted PBKDF2 hashes, not as plain text
- **Output:** PDF generation for printable forms, `.zip` bundles for transfer

## 🗂️ Project Structure

```text
fsi_checklist/
├── Views/             # Pages (Login, SignUp, Dashboard, Form, Sign-off, Settings, ...)
├── ViewModels/        # MVVM view models
├── Services/          # Database, Firebase auth, inspections, users, session, printing
├── Controls/          # Reusable UI controls (e.g. Dashboard buttons)
├── Resources/         # Styles, colors, fonts, images
├── AppShell.xaml      # Shell and routing
└── MauiProgram.cs     # Dependency injection and app startup
```

## 🚀 Getting Started

### Prerequisites

- [.NET SDK](https://dotnet.microsoft.com/download) matching the `TargetFramework` in the `.csproj`
- .NET MAUI workload:
  ```bash
  dotnet workload install maui
  ```
- **Visual Studio 2022 or later** with the *.NET Multi-platform App UI development* workload (recommended)
- For Android: an emulator or a physical device with USB debugging enabled
- For Windows: Windows 10 (build 19041) or later

### Installation

```bash
# 1. Clone the repository
git clone https://github.com/<your-org>/<your-repo>.git
cd <your-repo>

# 2. Restore dependencies
dotnet restore

# 3. Run on Android
dotnet build -t:Run -f net10.0-android

# 4. Or run on Windows
dotnet build -t:Run -f net10.0-windows10.0.19041.0
```

> Adjust the target framework monikers to match your `.csproj`. You can also open the solution in Visual Studio, pick a target, and press **F5**.

### Firebase setup

Email verification and password reset use Firebase Authentication.

1. Create a project in the [Firebase Console](https://console.firebase.google.com/).
2. Go to **Authentication → Sign-in method** and enable **Email/Password**.
3. Copy your project's **Web API Key** into the app's Firebase configuration.
4. *(Optional)* Customize the verification and reset emails under **Authentication → Templates**.

> ⚠️ Don't commit real API keys to a public repository. Use user secrets, environment variables, or a git-ignored config file.

## 🧭 How It Works

1. **Sign up** with your details and verify your email (first time only, needs internet).
2. **Log in**, and use the app offline from then on.
3. **Create an inspection** from the **+** button, then choose a checklist type.
4. Enter the **establishment details** and complete the **checklist**.
5. Add **photos**, then collect **signatures** and the **decision**.
6. **Lock** the inspection when it's final, then **print** or **export** it.

## 🔐 Data & Privacy

- Inspection data is stored **locally on the device** in SQLite.
- Passwords are hashed with a salted PBKDF2 and never stored in plain text.
- Exported bundles contain inspection data and photos. Share them only with trusted recipients.
- A locked inspection can no longer be edited.

## 🗺️ Roadmap

- [ ] Cloud backup and sync between devices
- [ ] iOS and macOS support
- [ ] Role-based access (inspector / approving officer)
- [ ] Dashboard analytics and summary reports
- [ ] In-app password reset with deep links

## 🤝 Contributing

Contributions are welcome.

1. Fork the repository
2. Create a feature branch: `git checkout -b feature/your-feature`
3. Commit your changes: `git commit -m "Add your feature"`
4. Push the branch: `git push origin feature/your-feature`
5. Open a Pull Request

## 📄 License

Specify your license here (for example, MIT). Add a `LICENSE` file to the repository root.

## 👨‍💻 Credits

Developed by **Ongcol Dev Team** © 2026

---

<p align="center"><i>Built to make fire-safety inspections faster, safer, and paperless.</i></p>
