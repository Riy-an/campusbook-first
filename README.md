# CampusBook — University Book Exchange System (Phase-1, Phase-2 & Administrator Module)

> **Target Framework:** .NET 10.0 (`net10.0`)  
> **Architecture Pattern:** N-Tier Layered Architecture with Facade Pattern  
> **Database Platform:** Microsoft SQL Server 2025 Express (`Server=.\\SQLEXPRESS;Database=CampusBookDb`)  
> **Authentication:** ASP.NET Core Secure Cookie Authentication with PBKDF2 Password Hashing  
> **Authorization:** Database-Driven Fine-Grained Permission System with ASP.NET Core Dynamic Policies  
> **Currency Format:** Bangladeshi Taka (`৳`)

---

## 1. Project Overview

**CampusBook** is a university-focused web application designed for academic textbook exchange and student resale. It empowers verified university students to share textbooks they no longer need and acquire required course materials safely on campus.

### Scope of Phase-1, Phase-2 & Administrator Module

#### Phase-1 Foundation
- **Student Profile Management:** Viewing and editing permitted profile fields, academic affiliation (department, batch, semester), contact phone with Bangladeshi number placeholders, biography, safe profile picture uploads, university ID card photo upload with a strict maximum limit of 3 changes per student, and a privacy-preserving public profile view.
- **Book Listing Management:** Publishing books for **Sale** (non-negative price in ৳) or **Exchange** (book-for-book trade). Includes condition ratings (New, Good, Fair, Poor), category and department categorization, cover image uploads, ownership verification, and optimistic concurrency locking.
- **Book Browsing, Search, Filtering, and Details:** Database-backed catalogue queries, full-text searches (title, author, ISBN), multi-facet filtering (category, department, condition, exchange type, price range), sorting (newest, lowest price, highest price), pagination, and book detail inspection.
- **Book Request & Exchange Management:** Full request lifecycle (Pending &rarr; Accepted &rarr; Completed / Rejected / Cancelled). Enforces reservation on acceptance, prevents double reservation, validates offered books in trades, and requires mutual handover confirmation from both the book owner and requesting student before declaring an exchange completed.
- **Student Dashboard & Navigation:** Quick metric cards backed by real database counts (active listings, reserved books, pending incoming, pending sent, completed exchanges, wishlist, wanted books, unread notifications, unread messages).

#### Phase-2 Enhancements & Architectural Changes
1. **Modified Registration & Immediate Login (Change One):**
   - Students can register with any valid email address (e.g., Gmail, Outlook, Yahoo) without university domain restrictions.
   - Separate mandatory fields for **Login/Personal Email** and **University Email** (`UniversityEmail`).
   - Required **University ID Card** photo or scan upload (`StudentIdCard`), securely validated (JPG/PNG/WebP, max 5MB) and stored privately on disk.
   - Email verification requirement removed: immediate login upon registration with zero confirmation gating.
2. **Elimination of Free Donation (Change Two):**
   - Book listings strictly support **Sale** and **Exchange**.
   - Donation removed from all active UI forms, search filters, detail cards, and dashboards.
   - Backend validation rejects Donation on creation and edit while safely preserving historical records.
   - All prices formatted with Bangladeshi Taka symbol (`৳`).
3. **Structured Exchange Offer Form (Change Three):**
   - When requesting a book listed for Exchange, the requester must fill a comprehensive structured offer: Title, Author, Category, Condition, and Description (required), plus ISBN, Edition, Year, Department, CourseCode, Notes, and optional cover image.
   - Optional prefill from requester's active listings.
   - Persisted as a dedicated `ExchangeOffer` entity linked 1:1 with `BookRequest`.
   - Owner inspects complete offer before deciding to accept or reject.
   - Acceptance reserves both books and auto-creates a communication channel.
4. **Wishlist Feature:**
   - Dedicated `WishlistItem` entity with unique compound index `(UserId, BookId)`.
   - One-click AJAX toggle button on book cards and book details.
   - "My Wishlist" view with status badges, direct request triggers, and removal controls.
   - Prevents students from wishlisting their own books.
5. **Wanted-Book Posts & Automated Matching:**
   - Students can post requests for books not currently in the catalogue (`WantedBook` entity).
   - Lifecycle management: `Active`, `Fulfilled`, `Closed`.
   - Multi-facet browsing and searching for student wanted posts.
   - Automated matching engine: when a new book is published, owners of matching wanted posts receive real-time in-app notifications.
6. **In-App Notification Center:**
   - `Notification` entity linked to user with read status tracking.
   - Navbar bell with live unread counter badge.
   - Notification events: Request Received, Request Accepted, Request Rejected, Request Cancelled, Book Unavailable, Handover Completed, Wanted Book Match, and New Chat Message.
   - Individual "Mark as Read" and bulk "Mark All as Read" capabilities.
7. **Direct Student Messaging (Conversation & Messages):**
   - 1:1 `Conversation` auto-provisioned upon request acceptance.
   - Secure sanitized chat (`Message` entity) preventing XSS/script injection.
   - Transitions to read-only mode once the exchange handover is completed.
8. **Exchange History Ledger:**
   - Dedicated exchange history view with summary metrics: Total Sold, Total Purchased, Total Exchanged.
   - Filters by transaction role: Sold, Purchased, Exchanged.
   - Preserves complete snapshot of offered trade books and timestamps.
9. **Database-Driven Fine-Grained Authorization:**
   - Database tables for individual permissions, permission groups, mappings, and per-user assignments with direct overrides.
   - ASP.NET Core dynamic policy provider and server-side authorization handlers.
   - 2-minute sliding memory cache with instant cache invalidation upon privilege alteration.

#### Administrator Module (Enterprise Governance & Control)
1. **Administrative Operations Center & Real-Time Dashboard (`/admin`):**
   - Live KPI cards: Total Students, Active vs Suspended, Verified vs Pending Verification, Total Books, Available vs Reserved vs Inactive, Active Requests vs Completed Transactions, Pending Abuse Reports.
   - Real-time recent activity stream: newly registered students, recent listings, recent exchange requests, and flagged reports.
   - Visual category distribution breakdown.
2. **Student Account Governance & ID Card Verification (`/admin/students`):**
   - Paginated student directory with full-text search (Name, Email, Student ID) and status filtering (Active/Suspended, Pending/Verified/Rejected).
   - Detailed student dossier inspecting academic affiliation, registration date, ID card change history (capped at 3), active listings, and transaction summary.
   - Side-by-side ID card photo modal inspection with instant 1-click **Verify** or **Reject** (with mandatory reason notes).
   - Student **Suspension & Reactivation**: Immediate fail-closed enforcement via `user.IsActive = false` and memory cache invalidation. Self-suspension protection strictly prevents administrators from suspending their own accounts.
3. **Book Listing Moderation (`/admin/books`):**
   - Catalogue-wide listing inspection with filters for search, category, and status.
   - Full details modal inspecting owner information, condition rating, pricing, and active requests.
   - Listing moderation actions: **Approve**, **Reject** with recorded violation reason, and **Archive**.
4. **Academic Classifications & Taxonomies (`/admin/categories`, `/admin/departments`, `/admin/courses`):**
   - Category management: Create, edit, toggle active status, with book count association and duplicate name validation.
   - Department management: Academic department definitions with unique code enforcement and active toggles.
   - Course catalog: Course codes and titles linked to parent departments with active toggles.
5. **Request & Exchange Monitoring (`/admin/requests`):**
   - Live oversight of all platform exchange requests and sales transactions.
   - Filter by status (`Pending`, `Accepted`, `Completed`, `Cancelled`, `Rejected`) and transaction type (`Sale`, `Exchange`).
   - Detailed inspection of trade offers, participant identities, and meeting notes.
   - Administrative cancellation intervention: allows admins to cancel stuck/abandoned transactions, automatically reverting reserved books back to `Available`.
6. **Complaints, Reports & Trust Center (`/admin/reports`):**
   - Student-facing reporting system (`/reports/create`) allowing students to report abusive users, misleading book listings, or inappropriate messages.
   - Administrative report triage: View submitted reports, inspect reported entities, assign reports to admins, and **Resolve** (with recorded resolution notes) or **Dismiss**.
7. **Exchange Feedback & Review Moderation (`/admin/reviews`):**
   - Post-exchange feedback inspection displaying ratings (1-5 stars) and student comments.
   - Content moderation controls: **Hide Review** (with recorded policy reason) and **Restore Review**.
8. **Platform Analytics & Secure CSV Exports (`/admin/analytics`):**
   - Comprehensive operational metrics: student verification rates, exchange completion ratios, category listing volume, and monthly transaction volumes.
   - Sanitized CSV export endpoints (`/admin/analytics/export/students`, `/admin/analytics/export/transactions`) with header sanitization and strict exclusion of sensitive credentials (passwords, tokens).
9. **Immutable Security Audit Trail (`/admin/audit-logs`):**
   - Dedicated `AuditLog` entity recording all administrative actions (admin ID, action code, target entity, target ID, details, IP address, UTC timestamp, success flag).
   - Paginated audit log search with action filtering and timestamp range queries.
10. **Fine-Grained Permission Catalog Oversight (`/admin/permissions`):**
    - Transparent permission catalog view grouping all 43 system permissions across Modules (Books, Requests, Wishlist, Messaging, Administration, etc.).

---

## 2. Architecture & Project Structure

The application adheres strictly to an **N-Tier Layered Architecture** with the **Facade Pattern** mediating between Presentation and Data Persistence:

```
CampusBook.sln
├── src/
│   ├── CampusBook.Entities/          # Domain POCO entities and business enums
│   │   ├── Book.cs                   # Academic book listing entity (with moderation metadata)
│   │   ├── BookRequest.cs            # Exchange request & handover tracking entity
│   │   ├── ExchangeOffer.cs          # Structured book-for-book trade offer entity (Phase-2)
│   │   ├── WishlistItem.cs           # User book wishlist entity (Phase-2)
│   │   ├── WantedBook.cs             # Wanted book request post entity (Phase-2)
│   │   ├── Notification.cs           # In-app student notification entity (Phase-2)
│   │   ├── Conversation.cs           # 1:1 request chat thread entity (Phase-2)
│   │   ├── Message.cs                # Sanitized conversation message entity (Phase-2)
│   │   ├── Course.cs                 # Academic course entity linked to Department (Admin)
│   │   ├── Report.cs                 # User/listing/message complaint report entity (Admin)
│   │   ├── ExchangeReview.cs         # Post-exchange rating & feedback entity (Admin)
│   │   ├── AuditLog.cs               # Immutable administrative security audit trail (Admin)
│   │   ├── BookCategory.cs           # Subject category lookup entity (with active toggle)
│   │   ├── Department.cs             # Academic department lookup entity (with active toggle)
│   │   ├── Role.cs                   # Baseline authorization roles (Student, Admin)
│   │   ├── Permission.cs             # Granular named permission entity (43 permissions)
│   │   ├── PermissionGroup.cs        # Role/group grouping entity (Student, Admin, Moderator)
│   │   ├── PermissionGroupMap.cs     # Group-to-permission mapping entity (Composite PK)
│   │   ├── UserPermission.cs         # User group assignments & direct permission overrides
│   │   ├── StudentProfile.cs         # 1:1 user profile extension entity (with verification tracking)
│   │   ├── User.cs                   # Student identity & credentials entity (with suspension tracking)
│   │   └── Enums...                  # BookCondition, ExchangeType, BookStatus, RequestStatus, StudentVerificationStatus, ReportTargetType, ReportStatus
│   │
│   ├── CampusBook.Framework/         # Common cross-cutting layer
│   │   ├── UrlRewrite.cs             # Centralized compile-time route string constants (including UrlRewrite.Admin.*)
│   │   ├── Permissions.cs            # Compile-time permission and group constants (43 fine-grained permissions)
│   │   └── Extensions.cs             # Date, price (৳), and string formatting extensions
│   │
│   ├── CampusBook.DataAccess/        # Persistence layer (EF Core 10.0)
│   │   ├── ApplicationDbContext.cs   # DbContext with Fluent API, deterministic seed data & cascade rules
│   │   ├── DesignTimeDbContextFactory.cs # EF CLI migration factory
│   │   ├── Interface/                # Repository contracts
│   │   │   ├── IRepository.cs        # Generic base repository contract
│   │   │   ├── IUserRepository.cs
│   │   │   ├── IPermissionRepository.cs # Database permission resolution contract
│   │   │   ├── IStudentProfileRepository.cs
│   │   │   ├── IBookRepository.cs
│   │   │   ├── IBookRequestRepository.cs
│   │   │   ├── ILookupRepository.cs
│   │   │   ├── IWishlistRepository.cs
│   │   │   ├── IWantedBookRepository.cs
│   │   │   ├── INotificationRepository.cs
│   │   │   ├── IConversationRepository.cs
│   │   │   ├── IAdminRepository.cs   # Administrative aggregates, filtering, moderation & analytics
│   │   │   └── IAuditLogRepository.cs # Immutable audit log recording and pagination
│   │   ├── Implementation/           # Concrete repository classes
│   │   │   ├── Repository.cs
│   │   │   ├── UserRepository.cs
│   │   │   ├── PermissionRepository.cs   # Effective permission evaluator with override logic
│   │   │   ├── StudentProfileRepository.cs
│   │   │   ├── BookRepository.cs     # Database-level filtering, search, and pagination
│   │   │   ├── BookRequestRepository.cs
│   │   │   ├── LookupRepository.cs
│   │   │   ├── WishlistRepository.cs
│   │   │   ├── WantedBookRepository.cs
│   │   │   ├── NotificationRepository.cs
│   │   │   ├── ConversationRepository.cs
│   │   │   ├── AdminRepository.cs
│   │   │   └── AuditLogRepository.cs
│   │   └── Migrations/               # EF Core database migrations
│   │       ├── 20261107100229_Shahed.cs
│   │       ├── 20261107160203_Campusbook.cs
│   │       ├── 20261113193632_Phase2Features.cs
│   │       ├── 20261114111904_AddIdCardChangeLimitToStudentProfile.cs
│   │       ├── 20261118041126_campusbook1.cs             # Consolidated full schema & fine-grained permissions
│   │       └── 20261121130838_AddAdminModule.cs          # Complete Administrator Module schema & static seed data
│   │
│   ├── CampusBook.Facade/            # Application business logic & orchestration
│   │   ├── DependencyInjection.cs    # AddCampusBookFacade extension method & memory cache
│   │   ├── Common/ServiceResult.cs   # Standardized operation result type
│   │   ├── Services/                 # Infrastructure services
│   │   │   ├── IEmailSender.cs
│   │   │   ├── DevelopmentEmailSender.cs
│   │   │   ├── IFileStorageService.cs
│   │   │   ├── FileStorageService.cs
│   │   │   ├── IAuditLogService.cs   # Administrative audit logging service
│   │   │   └── AuditLogService.cs
│   │   ├── ViewModels/               # Dedicated DTOs preventing overposting
│   │   │   ├── Account/              # Register, Login, Reset Password models
│   │   │   ├── Books/                # Book create, edit, filter, details models
│   │   │   ├── Profile/              # My profile, edit profile, public profile models
│   │   │   ├── Requests/             # Request creation, sent, received, offer details models
│   │   │   ├── Wishlist/             # Wishlist items & page models
│   │   │   ├── WantedBooks/          # Wanted book CRUD & filter models
│   │   │   ├── Notifications/        # In-app notifications models
│   │   │   ├── Messages/             # Conversation summary & message models
│   │   │   ├── History/              # Completed exchange transaction models
│   │   │   ├── Dashboard/            # Real-time metrics dashboard model
│   │   │   └── Admin/                # Comprehensive Administrator ViewModels (Dashboard, Students, Moderation, Categories, Reports, Analytics, AuditLogs)
│   │   ├── Interface/                # Facade contracts
│   │   │   ├── IUserFacade.cs
│   │   │   ├── IPermissionService.cs # Cached permission & assignment management contract
│   │   │   ├── IStudentProfileFacade.cs
│   │   │   ├── IBookFacade.cs
│   │   │   ├── IBookRequestFacade.cs
│   │   │   ├── IDashboardFacade.cs
│   │   │   ├── IWishlistFacade.cs
│   │   │   ├── IWantedBookFacade.cs
│   │   │   ├── INotificationFacade.cs
│   │   │   ├── IConversationFacade.cs
│   │   │   ├── IExchangeHistoryFacade.cs
│   │   │   └── IAdminFacade.cs       # Administrative operations orchestration facade
│   │   └── Implementation/           # Concrete facade implementations
│   │       ├── UserFacade.cs
│   │       ├── PermissionService.cs  # Sliding cache + instant invalidation
│   │       ├── StudentProfileFacade.cs
│   │       ├── BookFacade.cs
│   │       ├── BookRequestFacade.cs
│   │       ├── DashboardFacade.cs
│   │       ├── WishlistFacade.cs
│   │       ├── WantedBookFacade.cs
│   │       ├── NotificationFacade.cs
│   │       ├── ConversationFacade.cs
│   │       ├── ExchangeHistoryFacade.cs
│   │       └── AdminFacade.cs
│   │
│   └── CampusBook.Web.UI/            # Presentation layer (ASP.NET Core MVC)
│       ├── Authorization/            # ASP.NET Core dynamic authorization components
│       │   ├── PermissionRequirement.cs          # Authorization requirement
│       │   ├── PermissionAuthorizationHandler.cs # Fail-closed policy evaluation handler
│       │   ├── PermissionPolicyProvider.cs       # Dynamic "Permission:*" policy provider
│       │   └── HasPermissionAttribute.cs         # Declarative controller/action attribute
│       ├── Infrastructure/
│       │   └── AdminSeeder.cs        # Initial admin account seeder (admin@gmail.com)
│       ├── Controllers/              # Thin MVC controllers decorated with [HasPermission(...)]
│       │   ├── AccountController.cs
│       │   ├── ProfileController.cs
│       │   ├── BooksController.cs
│       │   ├── RequestsController.cs
│       │   ├── DashboardController.cs
│       │   ├── WishlistController.cs
│       │   ├── WantedBooksController.cs
│       │   ├── NotificationsController.cs
│       │   ├── MessagesController.cs
│       │   ├── HistoryController.cs
│       │   ├── HomeController.cs
│       │   ├── AdminController.cs    # Comprehensive 11-feature Administrator Controller
│       │   └── ReportsController.cs  # Student-facing abuse & violation reporting controller
│       ├── Views/                    # Razor Views with Bootstrap 5.3 & TagHelpers
│       │   ├── Admin/                # Complete admin suite (Index, Students, Books, Categories, Departments, Courses, Requests, Reports, Reviews, Analytics, AuditLogs, Permissions)
│       │   ├── Reports/              # Student report submission view
│       │   └── Shared/               # _Layout.cshtml (with admin pill) and _AdminLayout.cshtml (admin sidebar)
│       ├── wwwroot/                  # Static CSS, JS, Bootstrap, and upload folders
│       └── Program.cs                # Startup pipeline, DI registration, security policies & Admin seeder
│
└── tests/
    └── CampusBook.Tests/             # Automated test suite (xUnit, InMemory EF Core, Moq)
        ├── AuthenticationTests.cs    # Registration, personal/university emails, ID card, hashing, Taka formatting
        ├── ProfileTests.cs           # Profile retrieval, anti-overposting, public privacy
        ├── BookListingTests.cs       # Sale/Exchange rules, rejection of Donation, ownership security, reservations
        ├── BookCatalogueTests.cs     # Available status filters, ISBN search, price sorting, donation exclusion
        ├── BookRequestWorkflowTests.cs # Structured offer validation, trades, reservations, handover, chat provision
        ├── ControllerSecurityTests.cs # [Authorize] and [ValidateAntiForgeryToken] attribute verification
        ├── WishlistTests.cs          # Add, toggle, remove, self-book rejection, user isolation
        ├── WantedBookTests.cs        # Create, edit, close, matching listing notifications
        ├── NotificationTests.cs      # Creation, unread count, individual mark-read, mark-all-read
        ├── MessagingTests.cs         # Authorized chat, unauthorized rejection, XSS sanitization, read-only on complete
        ├── ExchangeHistoryTests.cs   # Completed ledger queries, sold/purchased/exchanged categorization, offer snapshots
        ├── PermissionAuthorizationTests.cs # Seed integrity, group permissions, direct overrides, fail-close, caching
        └── AdminModuleTests.cs       # Admin authorization, verification, suspension, moderation, classifications, reports, reviews, analytics, and audit logging
```

---

## 3. Database-Driven Fine-Grained Authorization System

CampusBook incorporates a robust, enterprise-grade, database-driven authorization system that decouples fine-grained permissions from simple static roles.

### Schema Design & Entity Relationships

The schema consists of 4 specialized authorization tables configured via Fluent API with strict referential integrity, cascading rules, and unique compound indexes:

```
+------------------+         +-----------------------+         +---------------------+
|   Permissions    |         |  PermissionGroupMaps  |         |  PermissionGroups   |
+------------------+         +-----------------------+         +---------------------+
| PermissionId (PK)|<-------+| PermissionGroupId(PK) |+------->| PermissionGroupId(PK|
| Name (Unique)    |         | PermissionId (PK)     |         | GroupName (Unique)  |
| Module           |         +-----------------------+         | Description         |
| Description      |                                           | IsSystem            |
| CreatedAt        |                                           | CreatedAt           |
+------------------+                                           +---------------------+
        ^                                                                 ^
        |                       +-------------------+                     |
        |                       |  UserPermissions  |                     |
        +-----------------------| UserPermissionId  |---------------------+
                                | UserId (FK)       |
                                | PermissionGroupId | (Nullable FK)
                                | PermissionId      | (Nullable FK)
                                | IsGranted (bool)  |
                                | CreatedAt         |
                                +-------------------+
                                          |
                                          v
                                +-------------------+
                                |       Users       |
                                +-------------------+
```

1. **`Permissions`**: Individual discrete actions named hierarchically (`Module.Action`).
2. **`PermissionGroups`**: Logical groupings of permissions (`Student`, `Admin`, `Moderator`).
3. **`PermissionGroupMaps`**: Many-to-many junction between `PermissionGroups` and `Permissions` with a composite primary key `(PermissionGroupId, PermissionId)`.
4. **`UserPermissions`**: User assignment table supporting both:
   - **Group Assignments**: `PermissionGroupId` specified, granting all group permissions.
   - **Direct Overrides**: `PermissionId` specified with `IsGranted = true` (direct grant) or `IsGranted = false` (direct deny/revocation).

### Seeded System Groups

The database migration seeds three default groups:
- **`Student` (Id: 1, System: true):** Standard student accounts for book exchange, requests, wishlist, wanted posts, messaging, and profile management.
- **`Moderator` (Id: 3, System: true):** Elevated student/staff accounts with cross-user content moderation authority (`Books.EditAny`, `Books.DeleteAny`, `WantedBooks.ManageAny`).
- **`Admin` (Id: 2, System: true):** System administrators with unrestricted platform permissions including user management and authorization configuration.

### Permission Catalog (29 Granular Permissions)

| Module | Permission Name | Description | Student | Moderator | Admin |
|:---|:---|:---|:---:|:---:|:---:|
| **Books** | `Books.View` | Browse catalogue, view public listings, and view own books | ✅ | ✅ | ✅ |
| | `Books.Create` | Create and publish new book listings | ✅ | ✅ | ✅ |
| | `Books.EditOwn` | Edit own published book listings | ✅ | ✅ | ✅ |
| | `Books.DeleteOwn` | Deactivate/delete own published book listings | ✅ | ✅ | ✅ |
| | `Books.EditAny` | Edit any book listing across the platform (Moderation) | ❌ | ✅ | ✅ |
| | `Books.DeleteAny` | Deactivate or remove any book listing (Moderation) | ❌ | ✅ | ✅ |
| **Requests** | `Requests.ViewOwn` | View sent and received exchange requests | ✅ | ✅ | ✅ |
| | `Requests.Create` | Send a new book exchange or purchase request | ✅ | ✅ | ✅ |
| | `Requests.ManageOwn` | Accept, reject, cancel, or confirm handover for own requests | ✅ | ✅ | ✅ |
| | `Requests.ManageAny` | Administratively resolve or cancel any request | ❌ | ❌ | ✅ |
| **Wishlist** | `Wishlist.ViewOwn` | View personal saved book wishlist | ✅ | ✅ | ✅ |
| | `Wishlist.ManageOwn` | Add and remove books from personal wishlist | ✅ | ✅ | ✅ |
| **WantedBooks** | `WantedBooks.View` | Browse wanted-book postings and view own posts | ✅ | ✅ | ✅ |
| | `WantedBooks.Create` | Post a request for a book not yet listed | ✅ | ✅ | ✅ |
| | `WantedBooks.EditOwn` | Edit own wanted-book request postings | ✅ | ✅ | ✅ |
| | `WantedBooks.DeleteOwn` | Close or remove own wanted-book postings | ✅ | ✅ | ✅ |
| | `WantedBooks.ManageAny` | Moderate, edit, or close any wanted-book posting | ❌ | ✅ | ✅ |
| **Messaging** | `Messaging.ViewOwn` | View personal conversation threads and chat history | ✅ | ✅ | ✅ |
| | `Messaging.Send` | Send direct messages in active exchange conversations | ✅ | ✅ | ✅ |
| **Notifications** | `Notifications.ViewOwn` | View personal notification stream and unread count | ✅ | ✅ | ✅ |
| | `Notifications.ManageOwn` | Mark notifications as read or clear notification center | ✅ | ✅ | ✅ |
| **History** | `History.ViewOwn` | View personal exchange transaction history ledger | ✅ | ✅ | ✅ |
| **Profile** | `Profile.ViewOwn` | View own complete student profile and dashboard | ✅ | ✅ | ✅ |
| | `Profile.EditOwn` | Edit permitted personal profile details and ID card | ✅ | ✅ | ✅ |
| | `Profile.ViewPublic` | View public sanitized student profile | ✅ | ✅ | ✅ |
| **Admin** | `Admin.Users.View` | View all registered student accounts and profiles | ❌ | ❌ | ✅ |
| | `Admin.Users.Manage` | Activate, deactivate, or edit user accounts | ❌ | ❌ | ✅ |
| | `Admin.Permissions.View` | View authorization groups and permission matrices | ❌ | ❌ | ✅ |
| | `Admin.Permissions.Manage`| Assign groups, grant direct permissions, or revoke rights | ❌ | ❌ | ✅ |

### Evaluation Pipeline & Security Precedence

Effective permissions are resolved by `IPermissionRepository.GetUserEffectivePermissionsAsync` using a strict fail-closed pipeline:

```
[Incoming Request]
       │
       ▼
[1. User Active Check] ──(IsActive == false or not found)──> [Return Empty / Deny Access]
       │ (Active)
       ▼
[2. Collect Group IDs] (Explicit UserPermission.PermissionGroupId + Baseline User.RoleId)
       │
       ▼
[3. Gather Group Permissions] (Query PermissionGroupMaps for all collected Group IDs)
       │
       ▼
[4. Direct User Overrides]
       ├─ If UserPermission has PermissionId with IsGranted == true  ──> Add Permission
       └─ If UserPermission has PermissionId with IsGranted == false ──> Strip Permission (Explicit Deny)
       │
       ▼
[Effective Permissions Set] ──> Cached in Memory (2 min sliding)
```

1. **Active Check:** If a user account is inactive (`IsActive = false`), the system immediately fails closed and returns an empty set.
2. **Backward Compatibility:** In addition to explicit `UserPermission` rows, the evaluation automatically includes `user.RoleId`. Existing users with `RoleId = 1` retain their Student permissions immediately upon migration without requiring manual data fixes.
3. **Explicit Deny Precedence:** If a direct `UserPermission` row exists with `IsGranted = false` for a permission, it overrides and strips that permission, even if granted by multiple assigned groups.
4. **Independent Ownership Enforcement:** Action permissions (e.g., `Books.EditOwn`, `Requests.ManageOwn`) are evaluated server-side by attributes, but resource ownership is checked independently in the Facade layer. A student with `Books.EditOwn` can never edit another student's listing.

### Performance Caching & Instant Invalidation

To eliminate database roundtrips on every HTTP request:
- Permissions are cached using ASP.NET Core `IMemoryCache` with a **2-minute sliding expiration** and **5-minute absolute expiration**.
- When an administrator modifies group assignments (`AssignGroupToUserAsync`, `RemoveGroupFromUserAsync`) or direct permissions (`GrantDirectPermissionAsync`, `RevokeDirectPermissionAsync`), the service immediately invokes `InvalidateUserPermissionsCache(userId)`.
- The user's updated authorization state takes effect on the very next HTTP request without waiting for cookie expiration.

### Server-Side Policy Enforcement

Protected controller actions are annotated using `[HasPermission(...)]`:

```csharp
[HttpPost]
[Route(UrlRewrite.Books.Create)]
[HasPermission(Permissions.Books.Create)]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Create(BookCreateViewModel model)
{
    // ...
}
```

The dynamic `PermissionPolicyProvider` translates any `HasPermission("Module.Action")` attribute into a `PermissionRequirement`. The `PermissionAuthorizationHandler` queries the cached `IPermissionService`. If the requirement is not met, the handler fails closed, resulting in an immediate HTTP `403 Forbidden` (or redirect to Login for unauthenticated requests).

---

## 4. Database Setup & Migrations

The database connection string is configured in `src/CampusBook.Web.UI/appsettings.json`:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=.\\SQLEXPRESS;Database=CampusBookDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True"
}
```

### Applying Migrations

The complete database schema—including Phase-1, Phase-2 features, ID card change limits, and the Fine-Grained Authorization system—is managed via EF Core migrations:

```powershell
dotnet ef database update --project src/CampusBook.DataAccess --startup-project src/CampusBook.Web.UI
```

**Key Migrations:**
- `20261118041126_campusbook1.cs` — Complete consolidated database schema including Phase-1, Phase-2 features (Wishlist, WantedBooks, Notifications, Messages, ExchangeOffers, ID card limit), fine-grained permissions (`Permissions`, `PermissionGroups`, `PermissionGroupMaps`, `UserPermissions`), and the full Administrator Module (`Courses`, `Reports`, `ExchangeReviews`, `AuditLogs`, suspension tracking on `Users`, verification tracking on `StudentProfiles`, moderation tracking on `Books`, active status toggles, and all 43 system permissions).

---

## 5. Automated Test Suite

The solution contains an automated test suite in `tests/CampusBook.Tests/` using xUnit, Entity Framework Core InMemory provider, and Moq.

### Test Execution

Run the complete test suite from the repository root:

```powershell
dotnet test CampusBook.sln
```

### Test Suite Summary (117 Tests — 100% Passing)

| Test Suite | Total Tests | Focus Areas |
|:---|:---:|:---|
| `AuthenticationTests.cs` | 7 | Personal email registration, university email mapping, mandatory ID card upload, immediate login, duplicate prevention, Taka currency formatting |
| `ProfileTests.cs` | 6 | Full profile retrieval, protection of sensitive fields during edit, privacy-preserving public profile, ID card photo update, 3-times max change limit enforcement, counter non-increment on other edits |
| `BookListingTests.cs` | 5 | Rejection of Donation type, price auto-zeroing for Exchange, non-negative price enforcement for Sale, unauthorized edit prevention, reserved book update locking |
| `BookCatalogueTests.cs` | 4 | Available book filtering, exclusion of historical Donation records, ISBN exact matching, price sorting |
| `BookRequestWorkflowTests.cs` | 7 | Self-request rejection, duplicate request prevention, structured offer validation for Exchange, competing request invalidation on accept, mutual handover completion |
| `ControllerSecurityTests.cs` | 18 | `[Authorize]` attribute enforcement on protected controllers/actions, `[ValidateAntiForgeryToken]` on state-modifying POST endpoints |
| `WishlistTests.cs` | 4 | Add to wishlist, prevent own book, toggle add/remove, user isolation |
| `WantedBookTests.cs` | 4 | Post creation, owner edit permission, closing posts, automated notification when matching book is published |
| `NotificationTests.cs` | 3 | Creation, live unread counter, single mark-as-read with user isolation, mark-all-read |
| `MessagingTests.cs` | 5 | Authorized chat between owner and requester, non-participant rejection, whitespace rejection, HTML/XSS sanitization, read-only mode upon exchange completion |
| `ExchangeHistoryTests.cs` | 2 | Completed transactions ledger, role breakdown (Sold, Purchased, Exchanged), preservation of offered book details |
| `PermissionAuthorizationTests.cs` | 38 | Seed integrity, default group permissions, admin full access, moderator elevation, legacy role inheritance, inactive fail-closed, direct grants/denials, sliding memory cache with instant invalidation, auto-group assignment during registration, ASP.NET Core authorization handler evaluation, and controller action attribute verification |
| `AdminModuleTests.cs` | 13 | Admin authorization policies, real-time KPI aggregates, student search/filter, ID verification status transitions, account suspension/reactivation, self-suspension protection, book moderation (approve/reject/archive), category & course management, request administrative cancellation with book release, abuse report lifecycle, review moderation, sanitized CSV exports, and immutable audit log recording |
| `PermissionsAndAppealsTests.cs` | 3 | Custom role CRUD with permission checkboxes, email-based user access syncing, 3-report auto-restriction with dynamic 1/2-report warning notifications, restricted login detection, appeal submission, and admin approval restoring access |
| `ExclusiveAuctionTests.cs` | 1 | Exclusive book auction creation, featured 1st-page listing, owner/low/tie bid rejection, outbid notifications, and automatic award to highest bidder on timer expiration |
| `PaymentAndAnalyticsTests.cs` | 2 | Minute-based exclusive auction duration validation, SSLCommerz sandbox checkout & official receipt generation with access isolation, and real-time admin analytics (sold revenue, payment method breakdown, user ranking leaderboard) |
| `AiFeaturesTests.cs` | 10 | `SemanticTextMatcher` permission tokenization, AI Book Finder fallback & Gemini intent parsing with unknown-category sanitization, auto-classification fallback & invalid-ID rejection, Admin AI Analyst fallback summary, `[ValidateAntiForgeryToken]` verification on AI POST actions, and Admin semantic search ranking |
| **Total** | **133** | **Comprehensive Automated Coverage across Student, Auction, Payment, AI & Admin Modules** |

---

## 6. Recent Feature Additions

### Exclusive Book Auctions (Days, Hours & Minutes Bidding)
- **Listing Option:** Students can publish a book as an **Exclusive Book (Live Auction)** (`ExchangeType.ExclusiveAuction`) with a **Base Bid Price (৳)** and custom duration supporting **Days, Hours, and Minutes** (1 minute up to 30 days, with quick presets: `5 Min`, `30 Min`, `1 Hr`, `6 Hrs`, `1 Day`, `3 Days`, `7 Days`).
- **Featured Top Placement & Premium Look:** Active exclusive auctions appear in a distinct dark-indigo & gold **Featured Exclusive Books — Live Bidding** showcase strip at the top of the Landing Page (`/`) and Page 1 of Browse Books (`/books`), complete with live ticking countdown timers.
- **Live Bidding & Auto-Award:** Students place bids starting at or above the base price (each new bid must exceed the current highest bid). Outbid students and book owners receive real-time notifications. When the countdown expires, the system automatically awards the book to the highest bidder, marks it `Reserved`, creates an accepted `BookRequest` + chat `Conversation`, and notifies both parties.

### Payment Module & SSLCommerz Sandbox Integration (Bangladesh)
- **Supported Listings:** Available for both **Book Sale** listings (direct checkout or from accepted requests) and **Exclusive Book Auctions** (winning bidder checkout from the awarded request).
- **SSLCommerz Free Sandbox API + Built-in Demo Checkout:**
  - Implemented via `ISslCommerzService` / `SslCommerzService` (`https://sandbox.sslcommerz.com/gwprocess/v4/api.php` & validation API) and `IPaymentFacade` / `PaymentFacade`.
  - Configure your free SSLCommerz Sandbox credentials in `src/CampusBook.Web.UI/appsettings.json` (obtain free test credentials at `https://developer.sslcommerz.com/registration/`):
    ```json
    "SslCommerz": {
      "StoreId": "your_sandbox_store_id",
      "StorePassword": "your_sandbox_store_password",
      "IsSandbox": true,
      "DemoFallbackEnabled": true
    }
    ```
  - Out of the box (with placeholder credentials or offline), CampusBook seamlessly routes to an interactive **SSLCommerz Bangladesh Sandbox Demo Checkout** (`/payments/sslcommerz-demo/{tranId}`) supporting **bKash, Nagad, Rocket, VISA, and MasterCard** test payments plus simulated failure/cancellation flows.
- **Official Printable Transaction Receipts (User & Admin):**
  - Users can view and print/save PDF receipts at `/payments/receipt/{id}` and browse their payment history under **My Payments** (`/payments`).
  - Administrators can monitor all platform payments, filter by status/search, and inspect/print any user's receipt at **Admin Portal → Payments & Receipts** (`/admin/payments`).

### Real-Time Visual Admin Analytics (Chart.js)
- **Live Auto-Refreshing Dashboard (`/admin/analytics`):** Powered by **Chart.js 4** and a real-time JSON endpoint (`/admin/analytics/live-data`) that auto-refreshes every 15 seconds (plus manual **Refresh Live** button):
  - **Monthly Sold Revenue (৳ BDT) & Book Volume** (dual-axis Bar + Line chart comparing Sold Books, Exchanged Books, and Sold Price revenue).
  - **Marketplace Composition** (Sold Books vs. Exchanged Books vs. Exclusive Auctions doughnut chart).
  - **Student Ranking Leaderboard** (Horizontal Bar Chart + ranked medal table by activity score, books sold, books exchanged, revenue earned, and ratings).
  - **Books by Academic Category**, **Monthly Student Registrations**, and **SSLCommerz Payment Methods Share**.

### Enhanced Admin Permissions & 3-Report Auto-Restriction with Appeals
- **Email & Checkbox Permission Management (`/admin/permissions`):** Assign roles and fine-grained permission checkboxes using **User Email** (instead of numeric User ID), create/edit/delete custom roles, and inspect or edit every user's granted access from a searchable detail list.
- **User Reporting, Dynamic Warning Countdown & Appeals:** Students can report other users directly from **Report Issue** (`/reports/create`), Browse Books cards, Book Details, and Public Profiles. Reported users receive dynamic warning notifications and a Dashboard warning banner (*1 report → 2 more before restriction*, *2 reports → 1 more before restriction*). Reaching **3 active reports** automatically restricts the account, shows a restriction message on login with an **Appeal for Admin Review** option (`/account/appeal`), and allows Admins to approve or reject appeals at `/admin/appeals` to restore access.

### UI, Dark Mode & AI Features
- **Dark / Light Mode Toggle:** Instant no-flash theme switcher in the topbar (`localStorage["cb-theme"]` with `prefers-color-scheme` fallback) using Bootstrap 5.3 `data-bs-theme` tokens and automatic Chart.js re-theming (`cbApplyChartTheme`).
- **Upgraded Collapsible Left Sidebar (`_Sidebar.cshtml`):** Deep indigo-violet gradient sidebar (light mode) and dark-slate indigo gradient (dark mode) with highlighted collapsible section groups (**Discover**, **Exchange Hub**, **Payments**, **Administration**, **Account**), persisted open/closed states, and smooth icon-only collapse on desktop + responsive mobile drawer.
- **Top Search & Filter Bar on Browse Books (`/books`):** Moved filters from the left sidebar to a full-width top bar with active filter chips, mobile collapsible facet row, 4-column responsive book grid, and quick **Ask the AI book finder** launcher.
- **Admin Semantic Command Search (`Ctrl+K`, `/admin/search`):** Available across the Admin Portal header; searches admin pages, settings, granular permissions (e.g., typing `Requests.ViewOwn` deep-links and highlights that permission in `/admin/permissions`), live students, and books, with an optional **Ask AI** fallback.
- **AI Book Finder Chat Widget (`/ai/book-assistant`):** Floating bottom-right assistant grounded strictly on live SQL Server catalogue data. Understands natural-language queries like *"I need a book related to Database Management System under 250 taka or exchange in fair condition"*, applies budget/type/condition filters with smart relaxation, and links directly to matching books.
- **Automatic Category & Department Classification (`/ai/suggest-classification`):** On **Publish Book** (`/books/create`) and **Edit Book**, students can click **Suggest with AI** (or blur the description field) to auto-select the best matching active Category and Department while retaining full manual override.
- **AI Analyst Summary (`/admin/ai/insights`):** Async, cached (30-min) executive summary card on the **Admin Dashboard** and **Analytics** page highlighting top performers, lagging/stale categories, user segments, risks, and actionable recommendations.
- **Gemini Configuration & Graceful Fallback:**
  - Configure your Google AI Studio API key **outside source control** via .NET User Secrets or environment variable:
    ```powershell
    dotnet user-secrets set "Gemini:ApiKey" "<YOUR_GEMINI_API_KEY>" --project src/CampusBook.Web.UI
    # Or environment variable:
    # Gemini__ApiKey=<YOUR_GEMINI_API_KEY>
    ```
  - Model setting in `appsettings.json` under `Gemini:Model` (default: `gemini-flash-latest`).
  - All AI endpoints are protected with ASP.NET Core fixed-window rate limiting (`15 req/min` per user/IP) and `[ValidateAntiForgeryToken]`, and automatically fall back to deterministic rule-based / semantic-matching logic when Gemini is offline or unconfigured.

---

## 7. Running Migrations & the Application

Apply all EF Core migrations (including `AddAccountAppealsAndReportedUser`, `AddExclusiveBookAuctions`, and `AddPaymentTransactions`) via Visual Studio Package Manager Console:

```powershell
Update-Database -Project CampusBook.DataAccess -StartupProject CampusBook.Web.UI
```

Or via .NET CLI:

```powershell
dotnet ef database update --project src/CampusBook.DataAccess --startup-project src/CampusBook.Web.UI
```

To run the web application locally:

```powershell
dotnet run --project src/CampusBook.Web.UI
```

Open your browser and navigate to:
- `https://localhost:7155` (HTTPS)
- `http://localhost:5248` (HTTP)

### Default Administrator Credentials
The application automatically seeds a default system administrator account upon first launch via `AdminSeeder`:
- **Email:** `admin@gmail.com`
- **Password:** `123456`
- **Role:** Administrator (`RoleId = 2`, `PermissionGroupId = 2` — Full Access to all 43 permissions)
- **Admin Portal Entry:** Click the **Admin Portal** button with the shield badge in the navigation bar, or navigate directly to `/admin`.

### Default Student Account Setup
- **Registration:** Any valid email address (e.g. `student@gmail.com`), University Email (`student@university.edu`), Student ID (e.g. `2026-CSE-001`), password (e.g. `Password123!`), and any sample ID card image file (PNG/JPG).
- **Immediate Login:** No email verification link required; sign in immediately using your personal email and password.
- **Default Permissions:** Every registered student account is immediately assigned the `Student` permission group, granting full textbook exchange, wishlist, wanted post, messaging, and profile capabilities.
