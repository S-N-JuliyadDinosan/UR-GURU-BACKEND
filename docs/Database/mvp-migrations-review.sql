IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    IF SCHEMA_ID(N'identity') IS NULL EXEC(N'CREATE SCHEMA [identity];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    IF SCHEMA_ID(N'catalog') IS NULL EXEC(N'CREATE SCHEMA [catalog];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    IF SCHEMA_ID(N'profiles') IS NULL EXEC(N'CREATE SCHEMA [profiles];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[Roles] (
        [Id] uniqueidentifier NOT NULL,
        [Description] nvarchar(256) NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_Roles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [catalog].[Streams] (
        [Id] uniqueidentifier NOT NULL,
        [Code] nvarchar(20) NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Streams] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [catalog].[Subjects] (
        [Id] uniqueidentifier NOT NULL,
        [Code] nvarchar(20) NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Subjects] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[Users] (
        [Id] uniqueidentifier NOT NULL,
        [FullName] nvarchar(200) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [SuspendedAtUtc] datetimeoffset NULL,
        [SuspensionReason] nvarchar(500) NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[RoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_RoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RoleClaims_Roles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [identity].[Roles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [catalog].[StreamSubjects] (
        [StreamId] uniqueidentifier NOT NULL,
        [SubjectId] uniqueidentifier NOT NULL,
        [IsMandatory] bit NOT NULL,
        CONSTRAINT [PK_StreamSubjects] PRIMARY KEY ([StreamId], [SubjectId]),
        CONSTRAINT [FK_StreamSubjects_Streams_StreamId] FOREIGN KEY ([StreamId]) REFERENCES [catalog].[Streams] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StreamSubjects_Subjects_SubjectId] FOREIGN KEY ([SubjectId]) REFERENCES [catalog].[Subjects] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [catalog].[SyllabusVersions] (
        [Id] uniqueidentifier NOT NULL,
        [SubjectId] uniqueidentifier NOT NULL,
        [VersionName] nvarchar(100) NOT NULL,
        [EffectiveYear] int NOT NULL,
        [IsCurrent] bit NOT NULL,
        CONSTRAINT [PK_SyllabusVersions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SyllabusVersions_Subjects_SubjectId] FOREIGN KEY ([SubjectId]) REFERENCES [catalog].[Subjects] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [profiles].[StudentProfiles] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Grade] int NOT NULL,
        [Medium] nvarchar(20) NOT NULL,
        [StreamId] uniqueidentifier NOT NULL,
        [School] nvarchar(200) NOT NULL,
        [District] nvarchar(100) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_StudentProfiles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudentProfiles_Streams_StreamId] FOREIGN KEY ([StreamId]) REFERENCES [catalog].[Streams] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StudentProfiles_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [profiles].[TeacherProfiles] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Headline] nvarchar(200) NOT NULL,
        [Bio] nvarchar(2000) NOT NULL,
        [NicNumber] nvarchar(20) NOT NULL,
        [VerificationStatus] int NOT NULL,
        [VerifiedAtUtc] datetimeoffset NULL,
        [VerifiedByAdminId] uniqueidentifier NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_TeacherProfiles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TeacherProfiles_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TeacherProfiles_Users_VerifiedByAdminId] FOREIGN KEY ([VerifiedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[UserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_UserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_UserClaims_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[UserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_UserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_UserLogins_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[UserRoles] (
        [UserId] uniqueidentifier NOT NULL,
        [RoleId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_UserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_UserRoles_Roles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [identity].[Roles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_UserRoles_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[UserSessions] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [RefreshTokenHash] nvarchar(256) NOT NULL,
        [ExpiresAtUtc] datetimeoffset NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [RevokedAtUtc] datetimeoffset NULL,
        [ReplacedBySessionId] nvarchar(100) NULL,
        CONSTRAINT [PK_UserSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_UserSessions_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [identity].[UserTokens] (
        [UserId] uniqueidentifier NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_UserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_UserTokens_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [catalog].[Topics] (
        [Id] uniqueidentifier NOT NULL,
        [SyllabusVersionId] uniqueidentifier NOT NULL,
        [UnitNumber] int NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [OrderIndex] int NOT NULL,
        CONSTRAINT [PK_Topics] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Topics_SyllabusVersions_SyllabusVersionId] FOREIGN KEY ([SyllabusVersionId]) REFERENCES [catalog].[SyllabusVersions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [catalog].[StudentSubjects] (
        [Id] uniqueidentifier NOT NULL,
        [StudentProfileId] uniqueidentifier NOT NULL,
        [SubjectId] uniqueidentifier NOT NULL,
        [EnrolledAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_StudentSubjects] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudentSubjects_StudentProfiles_StudentProfileId] FOREIGN KEY ([StudentProfileId]) REFERENCES [profiles].[StudentProfiles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_StudentSubjects_Subjects_SubjectId] FOREIGN KEY ([SubjectId]) REFERENCES [catalog].[Subjects] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [profiles].[TeacherIdentityDocuments] (
        [Id] uniqueidentifier NOT NULL,
        [TeacherProfileId] uniqueidentifier NOT NULL,
        [DocumentType] nvarchar(50) NOT NULL,
        [SecureStorageKey] nvarchar(500) NOT NULL,
        [ContentType] nvarchar(100) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [UploadedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_TeacherIdentityDocuments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TeacherIdentityDocuments_TeacherProfiles_TeacherProfileId] FOREIGN KEY ([TeacherProfileId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE TABLE [profiles].[TeacherVerificationReviews] (
        [Id] uniqueidentifier NOT NULL,
        [TeacherProfileId] uniqueidentifier NOT NULL,
        [ReviewedByAdminId] uniqueidentifier NOT NULL,
        [Status] int NOT NULL,
        [ReviewNotes] nvarchar(1000) NOT NULL,
        [ReviewedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_TeacherVerificationReviews] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TeacherVerificationReviews_TeacherProfiles_TeacherProfileId] FOREIGN KEY ([TeacherProfileId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TeacherVerificationReviews_Users_ReviewedByAdminId] FOREIGN KEY ([ReviewedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'ConcurrencyStamp', N'Description', N'Name', N'NormalizedName') AND [object_id] = OBJECT_ID(N'[identity].[Roles]'))
        SET IDENTITY_INSERT [identity].[Roles] ON;
    EXEC(N'INSERT INTO [identity].[Roles] ([Id], [ConcurrencyStamp], [Description], [Name], [NormalizedName])
    VALUES (''11111111-1111-1111-1111-111111111111'', N''4ecc58c2-3ab8-448a-80e4-fa63a600d51a'', N''Student account'', N''Student'', N''STUDENT''),
    (''22222222-2222-2222-2222-222222222222'', N''209da09a-1302-402e-b652-9d59adf0c214'', N''Teacher account'', N''Teacher'', N''TEACHER''),
    (''33333333-3333-3333-3333-333333333333'', N''48a21aa6-f49f-4139-8e53-1a3d5a949754'', N''Platform Administrator'', N''Admin'', N''ADMIN'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'ConcurrencyStamp', N'Description', N'Name', N'NormalizedName') AND [object_id] = OBJECT_ID(N'[identity].[Roles]'))
        SET IDENTITY_INSERT [identity].[Roles] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Code', N'Description', N'IsActive', N'Name') AND [object_id] = OBJECT_ID(N'[catalog].[Streams]'))
        SET IDENTITY_INSERT [catalog].[Streams] ON;
    EXEC(N'INSERT INTO [catalog].[Streams] ([Id], [Code], [Description], [IsActive], [Name])
    VALUES (''44444444-4444-4444-4444-444444444444'', N''BIO'', N''Biology, Chemistry, Physics'', CAST(1 AS bit), N''Biological Science''),
    (''55555555-5555-5555-5555-555555555555'', N''MATHS'', N''Combined Mathematics, Chemistry, Physics'', CAST(1 AS bit), N''Physical Science / Maths'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Code', N'Description', N'IsActive', N'Name') AND [object_id] = OBJECT_ID(N'[catalog].[Streams]'))
        SET IDENTITY_INSERT [catalog].[Streams] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Code', N'IsActive', N'Name') AND [object_id] = OBJECT_ID(N'[catalog].[Subjects]'))
        SET IDENTITY_INSERT [catalog].[Subjects] ON;
    EXEC(N'INSERT INTO [catalog].[Subjects] ([Id], [Code], [IsActive], [Name])
    VALUES (''66666666-6666-6666-6666-666666666661'', N''BIO'', CAST(1 AS bit), N''Biology''),
    (''66666666-6666-6666-6666-666666666662'', N''CHEM'', CAST(1 AS bit), N''Chemistry''),
    (''66666666-6666-6666-6666-666666666663'', N''PHYS'', CAST(1 AS bit), N''Physics''),
    (''66666666-6666-6666-6666-666666666664'', N''CMATH'', CAST(1 AS bit), N''Combined Mathematics'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Code', N'IsActive', N'Name') AND [object_id] = OBJECT_ID(N'[catalog].[Subjects]'))
        SET IDENTITY_INSERT [catalog].[Subjects] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'StreamId', N'SubjectId', N'IsMandatory') AND [object_id] = OBJECT_ID(N'[catalog].[StreamSubjects]'))
        SET IDENTITY_INSERT [catalog].[StreamSubjects] ON;
    EXEC(N'INSERT INTO [catalog].[StreamSubjects] ([StreamId], [SubjectId], [IsMandatory])
    VALUES (''44444444-4444-4444-4444-444444444444'', ''66666666-6666-6666-6666-666666666661'', CAST(1 AS bit)),
    (''44444444-4444-4444-4444-444444444444'', ''66666666-6666-6666-6666-666666666662'', CAST(1 AS bit)),
    (''44444444-4444-4444-4444-444444444444'', ''66666666-6666-6666-6666-666666666663'', CAST(1 AS bit)),
    (''55555555-5555-5555-5555-555555555555'', ''66666666-6666-6666-6666-666666666662'', CAST(1 AS bit)),
    (''55555555-5555-5555-5555-555555555555'', ''66666666-6666-6666-6666-666666666663'', CAST(1 AS bit)),
    (''55555555-5555-5555-5555-555555555555'', ''66666666-6666-6666-6666-666666666664'', CAST(1 AS bit))');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'StreamId', N'SubjectId', N'IsMandatory') AND [object_id] = OBJECT_ID(N'[catalog].[StreamSubjects]'))
        SET IDENTITY_INSERT [catalog].[StreamSubjects] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_RoleClaims_RoleId] ON [identity].[RoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [identity].[Roles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Streams_Code] ON [catalog].[Streams] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_StreamSubjects_SubjectId] ON [catalog].[StreamSubjects] ([SubjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_StudentProfiles_StreamId] ON [profiles].[StudentProfiles] ([StreamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StudentProfiles_UserId] ON [profiles].[StudentProfiles] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StudentSubjects_StudentProfileId_SubjectId] ON [catalog].[StudentSubjects] ([StudentProfileId], [SubjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_StudentSubjects_SubjectId] ON [catalog].[StudentSubjects] ([SubjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Subjects_Code] ON [catalog].[Subjects] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_SyllabusVersions_SubjectId] ON [catalog].[SyllabusVersions] ([SubjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_TeacherIdentityDocuments_TeacherProfileId] ON [profiles].[TeacherIdentityDocuments] ([TeacherProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_TeacherProfiles_NicNumber] ON [profiles].[TeacherProfiles] ([NicNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TeacherProfiles_UserId] ON [profiles].[TeacherProfiles] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_TeacherProfiles_VerifiedByAdminId] ON [profiles].[TeacherProfiles] ([VerifiedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_TeacherVerificationReviews_ReviewedByAdminId] ON [profiles].[TeacherVerificationReviews] ([ReviewedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_TeacherVerificationReviews_TeacherProfileId] ON [profiles].[TeacherVerificationReviews] ([TeacherProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_Topics_SyllabusVersionId] ON [catalog].[Topics] ([SyllabusVersionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_UserClaims_UserId] ON [identity].[UserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_UserLogins_UserId] ON [identity].[UserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_UserRoles_RoleId] ON [identity].[UserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [identity].[Users] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [identity].[Users] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_UserSessions_RefreshTokenHash] ON [identity].[UserSessions] ([RefreshTokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    CREATE INDEX [IX_UserSessions_UserId] ON [identity].[UserSessions] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123064336_M001_IdentityAndCurriculum'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123064336_M001_IdentityAndCurriculum', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    IF SCHEMA_ID(N'classes') IS NULL EXEC(N'CREATE SCHEMA [classes];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    IF SCHEMA_ID(N'commerce') IS NULL EXEC(N'CREATE SCHEMA [commerce];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE TABLE [classes].[ClassOfferings] (
        [Id] uniqueidentifier NOT NULL,
        [TeacherProfileId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [Grade] int NOT NULL,
        [Medium] nvarchar(50) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_ClassOfferings] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ClassOfferings_Grade] CHECK ([Grade] IN (12, 13)),
        CONSTRAINT [FK_ClassOfferings_TeacherProfiles_TeacherProfileId] FOREIGN KEY ([TeacherProfileId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE TABLE [commerce].[PricingPolicies] (
        [Id] uniqueidentifier NOT NULL,
        [HourlyRate] decimal(18,2) NOT NULL,
        [CommissionPercentage] decimal(5,2) NOT NULL,
        [MaximumBatchCapacity] int NOT NULL DEFAULT 20,
        [EffectiveFromUtc] datetimeoffset NOT NULL,
        [EffectiveToUtc] datetimeoffset NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [CreatedByAdminId] uniqueidentifier NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_PricingPolicies] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_PricingPolicies_Capacity] CHECK ([MaximumBatchCapacity] BETWEEN 1 AND 20),
        CONSTRAINT [CK_PricingPolicies_Commission] CHECK ([CommissionPercentage] BETWEEN 0 AND 100),
        CONSTRAINT [CK_PricingPolicies_HourlyRate] CHECK ([HourlyRate] >= 0),
        CONSTRAINT [FK_PricingPolicies_Users_CreatedByAdminId] FOREIGN KEY ([CreatedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE TABLE [classes].[ClassBatches] (
        [Id] uniqueidentifier NOT NULL,
        [ClassOfferingId] uniqueidentifier NOT NULL,
        [BatchName] nvarchar(100) NOT NULL,
        [Capacity] int NOT NULL DEFAULT 20,
        [Status] nvarchar(50) NOT NULL,
        [StartsOn] date NOT NULL,
        [EndsOn] date NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_ClassBatches] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ClassBatches_Capacity] CHECK ([Capacity] BETWEEN 1 AND 20),
        CONSTRAINT [FK_ClassBatches_ClassOfferings_ClassOfferingId] FOREIGN KEY ([ClassOfferingId]) REFERENCES [classes].[ClassOfferings] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE TABLE [classes].[ClassSubjects] (
        [ClassOfferingId] uniqueidentifier NOT NULL,
        [SubjectId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_ClassSubjects] PRIMARY KEY ([ClassOfferingId], [SubjectId]),
        CONSTRAINT [FK_ClassSubjects_ClassOfferings_ClassOfferingId] FOREIGN KEY ([ClassOfferingId]) REFERENCES [classes].[ClassOfferings] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ClassSubjects_Subjects_SubjectId] FOREIGN KEY ([SubjectId]) REFERENCES [catalog].[Subjects] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE TABLE [classes].[BatchSchedules] (
        [Id] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NOT NULL,
        [DayOfWeek] int NOT NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [TimeZoneId] nvarchar(50) NOT NULL DEFAULT N'Asia/Colombo',
        [EffectiveFrom] date NOT NULL,
        [EffectiveTo] date NULL,
        CONSTRAINT [PK_BatchSchedules] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_BatchSchedules_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE TABLE [classes].[BatchSeatReservations] (
        [Id] uniqueidentifier NOT NULL,
        [StudentId] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NOT NULL,
        [OrderId] uniqueidentifier NULL,
        [Status] nvarchar(50) NOT NULL,
        [ExpiresAtUtc] datetimeoffset NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_BatchSeatReservations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_BatchSeatReservations_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_BatchSeatReservations_StudentProfiles_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [profiles].[StudentProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE TABLE [classes].[Enrollments] (
        [Id] uniqueidentifier NOT NULL,
        [StudentId] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NOT NULL,
        [OrderId] uniqueidentifier NULL,
        [Status] nvarchar(50) NOT NULL,
        [AccessStartsAtUtc] datetimeoffset NOT NULL,
        [AccessEndsAtUtc] datetimeoffset NULL,
        [EnrolledAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_Enrollments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Enrollments_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Enrollments_StudentProfiles_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [profiles].[StudentProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_BatchSchedules_BatchId_DayOfWeek] ON [classes].[BatchSchedules] ([BatchId], [DayOfWeek]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_BatchSeatReservations_BatchId_Status_ExpiresAtUtc] ON [classes].[BatchSeatReservations] ([BatchId], [Status], [ExpiresAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_BatchSeatReservations_StudentId] ON [classes].[BatchSeatReservations] ([StudentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_ClassBatches_ClassOfferingId_Status] ON [classes].[ClassBatches] ([ClassOfferingId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_ClassOfferings_Status_Grade_Medium] ON [classes].[ClassOfferings] ([Status], [Grade], [Medium]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_ClassOfferings_TeacherProfileId] ON [classes].[ClassOfferings] ([TeacherProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_ClassSubjects_SubjectId] ON [classes].[ClassSubjects] ([SubjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_Enrollments_BatchId_StudentId_Status] ON [classes].[Enrollments] ([BatchId], [StudentId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_Enrollments_OrderId] ON [classes].[Enrollments] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_Enrollments_StudentId] ON [classes].[Enrollments] ([StudentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_PricingPolicies_CreatedByAdminId] ON [commerce].[PricingPolicies] ([CreatedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    CREATE INDEX [IX_PricingPolicies_IsActive_EffectiveFromUtc] ON [commerce].[PricingPolicies] ([IsActive], [EffectiveFromUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073620_M002_ClassesPricingAndEnrollment'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123073620_M002_ClassesPricingAndEnrollment', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    IF SCHEMA_ID(N'media') IS NULL EXEC(N'CREATE SCHEMA [media];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    IF SCHEMA_ID(N'payouts') IS NULL EXEC(N'CREATE SCHEMA [payouts];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    IF SCHEMA_ID(N'resources') IS NULL EXEC(N'CREATE SCHEMA [resources];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [media].[DemoVideos] (
        [Id] uniqueidentifier NOT NULL,
        [TeacherProfileId] uniqueidentifier NOT NULL,
        [ClassOfferingId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [SecureStorageKey] nvarchar(500) NOT NULL,
        [ProviderAssetId] nvarchar(200) NULL,
        [ContentType] nvarchar(100) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [DurationSeconds] int NOT NULL,
        [ProcessingStatus] nvarchar(50) NOT NULL,
        [ModerationStatus] nvarchar(50) NOT NULL,
        [ReviewedByAdminId] uniqueidentifier NULL,
        [ReviewedAtUtc] datetimeoffset NULL,
        [RejectionReason] nvarchar(500) NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [PublishedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_DemoVideos] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_DemoVideos_Duration] CHECK ([DurationSeconds] >= 0),
        CONSTRAINT [CK_DemoVideos_Size] CHECK ([FileSizeBytes] >= 0),
        CONSTRAINT [FK_DemoVideos_ClassOfferings_ClassOfferingId] FOREIGN KEY ([ClassOfferingId]) REFERENCES [classes].[ClassOfferings] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DemoVideos_TeacherProfiles_TeacherProfileId] FOREIGN KEY ([TeacherProfileId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DemoVideos_Users_ReviewedByAdminId] FOREIGN KEY ([ReviewedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [payouts].[FinancialLedgerEntries] (
        [Id] uniqueidentifier NOT NULL,
        [TransactionGroupId] uniqueidentifier NOT NULL,
        [EntryType] int NOT NULL,
        [AccountCode] nvarchar(50) NOT NULL,
        [DebitAmount] decimal(18,2) NOT NULL DEFAULT 0.0,
        [CreditAmount] decimal(18,2) NOT NULL DEFAULT 0.0,
        [CurrencyCode] nvarchar(10) NOT NULL DEFAULT N'LKR',
        [SourceType] nvarchar(50) NOT NULL,
        [SourceId] uniqueidentifier NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_FinancialLedgerEntries] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Ledger_Credit] CHECK ([CreditAmount] >= 0),
        CONSTRAINT [CK_Ledger_Debit] CHECK ([DebitAmount] >= 0)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [resources].[LearningMaterials] (
        [Id] uniqueidentifier NOT NULL,
        [ClassOfferingId] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NULL,
        [UploadedByTeacherId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [OriginalFileName] nvarchar(255) NOT NULL,
        [ContentType] nvarchar(100) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [SecureStorageKey] nvarchar(500) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [WithdrawnAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_LearningMaterials] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LearningMaterials_Size] CHECK ([FileSizeBytes] >= 0),
        CONSTRAINT [FK_LearningMaterials_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LearningMaterials_ClassOfferings_ClassOfferingId] FOREIGN KEY ([ClassOfferingId]) REFERENCES [classes].[ClassOfferings] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LearningMaterials_TeacherProfiles_UploadedByTeacherId] FOREIGN KEY ([UploadedByTeacherId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [commerce].[Orders] (
        [Id] uniqueidentifier NOT NULL,
        [StudentId] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NOT NULL,
        [PricingPolicyId] uniqueidentifier NOT NULL,
        [HourlyRateSnapshot] decimal(18,2) NOT NULL,
        [BillableHoursSnapshot] decimal(18,2) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [CurrencyCode] nvarchar(10) NOT NULL DEFAULT N'LKR',
        [Status] nvarchar(50) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [ExpiresAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Orders_Amount] CHECK ([Amount] >= 0),
        CONSTRAINT [FK_Orders_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Orders_PricingPolicies_PricingPolicyId] FOREIGN KEY ([PricingPolicyId]) REFERENCES [commerce].[PricingPolicies] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Orders_StudentProfiles_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [profiles].[StudentProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [payouts].[TeacherPayouts] (
        [Id] uniqueidentifier NOT NULL,
        [TeacherProfileId] uniqueidentifier NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [CurrencyCode] nvarchar(10) NOT NULL DEFAULT N'LKR',
        [Status] nvarchar(50) NOT NULL,
        [ApprovedByAdminId] uniqueidentifier NULL,
        [ProcessedByAdminId] uniqueidentifier NULL,
        [BankReference] nvarchar(100) NULL,
        [ProcessedAtUtc] datetimeoffset NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_TeacherPayouts] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_TeacherPayouts_Amount] CHECK ([Amount] > 0),
        CONSTRAINT [FK_TeacherPayouts_TeacherProfiles_TeacherProfileId] FOREIGN KEY ([TeacherProfileId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TeacherPayouts_Users_ApprovedByAdminId] FOREIGN KEY ([ApprovedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TeacherPayouts_Users_ProcessedByAdminId] FOREIGN KEY ([ProcessedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [commerce].[Payments] (
        [Id] uniqueidentifier NOT NULL,
        [OrderId] uniqueidentifier NOT NULL,
        [ProviderName] nvarchar(50) NOT NULL DEFAULT N'PayHere',
        [ProviderTransactionId] nvarchar(100) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [CurrencyCode] nvarchar(10) NOT NULL DEFAULT N'LKR',
        [Status] nvarchar(50) NOT NULL,
        [VerifiedAtUtc] datetimeoffset NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Payments_Amount] CHECK ([Amount] >= 0),
        CONSTRAINT [FK_Payments_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [commerce].[Orders] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [payouts].[TeacherEarnings] (
        [Id] uniqueidentifier NOT NULL,
        [TeacherProfileId] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NOT NULL,
        [OrderId] uniqueidentifier NULL,
        [EligibleCompletedHours] decimal(18,2) NOT NULL,
        [GrossAmount] decimal(18,2) NOT NULL,
        [CommissionAmount] decimal(18,2) NOT NULL,
        [NetAmount] decimal(18,2) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CalculatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_TeacherEarnings] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_TeacherEarnings_Commission] CHECK ([CommissionAmount] >= 0),
        CONSTRAINT [CK_TeacherEarnings_Gross] CHECK ([GrossAmount] >= 0),
        CONSTRAINT [CK_TeacherEarnings_Net] CHECK ([NetAmount] >= 0),
        CONSTRAINT [FK_TeacherEarnings_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TeacherEarnings_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [commerce].[Orders] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_TeacherEarnings_TeacherProfiles_TeacherProfileId] FOREIGN KEY ([TeacherProfileId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [commerce].[PaymentEvents] (
        [Id] uniqueidentifier NOT NULL,
        [PaymentId] uniqueidentifier NULL,
        [ProviderName] nvarchar(50) NOT NULL,
        [ProviderEventId] nvarchar(100) NOT NULL,
        [EventType] nvarchar(100) NOT NULL,
        [ReceivedAtUtc] datetimeoffset NOT NULL,
        [ProcessedAtUtc] datetimeoffset NULL,
        [ProcessingStatus] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_PaymentEvents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PaymentEvents_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [commerce].[Payments] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE TABLE [commerce].[Refunds] (
        [Id] uniqueidentifier NOT NULL,
        [OrderId] uniqueidentifier NOT NULL,
        [PaymentId] uniqueidentifier NOT NULL,
        [RequestedByUserId] uniqueidentifier NOT NULL,
        [Reason] nvarchar(500) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [ReviewedByAdminId] uniqueidentifier NULL,
        [ReviewedAtUtc] datetimeoffset NULL,
        [ProcessedAtUtc] datetimeoffset NULL,
        [ExternalReference] nvarchar(100) NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Refunds] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Refunds_Amount] CHECK ([Amount] > 0),
        CONSTRAINT [FK_Refunds_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [commerce].[Orders] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Refunds_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [commerce].[Payments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Refunds_Users_RequestedByUserId] FOREIGN KEY ([RequestedByUserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Refunds_Users_ReviewedByAdminId] FOREIGN KEY ([ReviewedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_BatchSeatReservations_OrderId] ON [classes].[BatchSeatReservations] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_DemoVideos_ClassOfferingId_ModerationStatus] ON [media].[DemoVideos] ([ClassOfferingId], [ModerationStatus]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_DemoVideos_ReviewedByAdminId] ON [media].[DemoVideos] ([ReviewedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_DemoVideos_TeacherProfileId] ON [media].[DemoVideos] ([TeacherProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_FinancialLedgerEntries_SourceType_SourceId] ON [payouts].[FinancialLedgerEntries] ([SourceType], [SourceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_FinancialLedgerEntries_TransactionGroupId] ON [payouts].[FinancialLedgerEntries] ([TransactionGroupId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_LearningMaterials_BatchId] ON [resources].[LearningMaterials] ([BatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_LearningMaterials_ClassOfferingId] ON [resources].[LearningMaterials] ([ClassOfferingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_LearningMaterials_UploadedByTeacherId] ON [resources].[LearningMaterials] ([UploadedByTeacherId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Orders_BatchId] ON [commerce].[Orders] ([BatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Orders_PricingPolicyId] ON [commerce].[Orders] ([PricingPolicyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Orders_Status] ON [commerce].[Orders] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Orders_StudentId_BatchId] ON [commerce].[Orders] ([StudentId], [BatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_PaymentEvents_PaymentId] ON [commerce].[PaymentEvents] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_PaymentEvents_ProcessingStatus] ON [commerce].[PaymentEvents] ([ProcessingStatus]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PaymentEvents_ProviderName_ProviderEventId] ON [commerce].[PaymentEvents] ([ProviderName], [ProviderEventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Payments_OrderId] ON [commerce].[Payments] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Payments_ProviderName_ProviderTransactionId] ON [commerce].[Payments] ([ProviderName], [ProviderTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Payments_Status] ON [commerce].[Payments] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Refunds_OrderId] ON [commerce].[Refunds] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Refunds_PaymentId] ON [commerce].[Refunds] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Refunds_RequestedByUserId] ON [commerce].[Refunds] ([RequestedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Refunds_ReviewedByAdminId] ON [commerce].[Refunds] ([ReviewedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_Refunds_Status] ON [commerce].[Refunds] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_TeacherEarnings_BatchId] ON [payouts].[TeacherEarnings] ([BatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_TeacherEarnings_OrderId] ON [payouts].[TeacherEarnings] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_TeacherEarnings_Status] ON [payouts].[TeacherEarnings] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_TeacherEarnings_TeacherProfileId_BatchId] ON [payouts].[TeacherEarnings] ([TeacherProfileId], [BatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_TeacherPayouts_ApprovedByAdminId] ON [payouts].[TeacherPayouts] ([ApprovedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_TeacherPayouts_ProcessedByAdminId] ON [payouts].[TeacherPayouts] ([ProcessedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    CREATE INDEX [IX_TeacherPayouts_TeacherProfileId_Status] ON [payouts].[TeacherPayouts] ([TeacherProfileId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    ALTER TABLE [classes].[BatchSeatReservations] ADD CONSTRAINT [FK_BatchSeatReservations_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [commerce].[Orders] ([Id]) ON DELETE SET NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    ALTER TABLE [classes].[Enrollments] ADD CONSTRAINT [FK_Enrollments_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [commerce].[Orders] ([Id]) ON DELETE SET NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123073913_M003_PaymentsMediaAndLearningResources'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123073913_M003_PaymentsMediaAndLearningResources', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    IF SCHEMA_ID(N'xact') IS NULL EXEC(N'CREATE SCHEMA [xact];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    IF SCHEMA_ID(N'live') IS NULL EXEC(N'CREATE SCHEMA [live];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE TABLE [xact].[ExternalQuestionSources] (
        [Id] uniqueidentifier NOT NULL,
        [ProviderCode] nvarchar(50) NOT NULL,
        [DisplayName] nvarchar(200) NOT NULL,
        [IsActive] bit NOT NULL,
        [PermissionStatus] nvarchar(50) NOT NULL,
        [PermissionReference] nvarchar(200) NULL,
        [PermissionReviewedAtUtc] datetimeoffset NULL,
        [AllowedCachingPolicy] nvarchar(50) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_ExternalQuestionSources] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE TABLE [live].[LiveSessions] (
        [Id] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [ScheduledStartAtUtc] datetimeoffset NOT NULL,
        [ScheduledEndAtUtc] datetimeoffset NOT NULL,
        [ProviderName] nvarchar(50) NOT NULL DEFAULT N'LiveKit',
        [ProviderSessionId] nvarchar(100) NULL,
        [Status] nvarchar(50) NOT NULL,
        [ActualStartAtUtc] datetimeoffset NULL,
        [ActualEndAtUtc] datetimeoffset NULL,
        [CancelledAtUtc] datetimeoffset NULL,
        [CancellationReason] nvarchar(500) NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_LiveSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LiveSessions_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE TABLE [xact].[XactExams] (
        [Id] uniqueidentifier NOT NULL,
        [ExamType] nvarchar(50) NOT NULL,
        [SubjectId] uniqueidentifier NOT NULL,
        [Medium] nvarchar(50) NOT NULL,
        [OwnerTeacherId] uniqueidentifier NULL,
        [Title] nvarchar(200) NOT NULL,
        [DurationMinutes] int NOT NULL,
        [QuestionCount] int NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_XactExams] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_XactExams_Duration] CHECK ([DurationMinutes] > 0),
        CONSTRAINT [CK_XactExams_Questions] CHECK ([QuestionCount] >= 0),
        CONSTRAINT [FK_XactExams_Subjects_SubjectId] FOREIGN KEY ([SubjectId]) REFERENCES [catalog].[Subjects] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_XactExams_TeacherProfiles_OwnerTeacherId] FOREIGN KEY ([OwnerTeacherId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE TABLE [live].[LiveAttendances] (
        [Id] uniqueidentifier NOT NULL,
        [LiveSessionId] uniqueidentifier NOT NULL,
        [StudentId] uniqueidentifier NOT NULL,
        [JoinedAtUtc] datetimeoffset NOT NULL,
        [LeftAtUtc] datetimeoffset NULL,
        [ProviderParticipantId] nvarchar(100) NULL,
        [DurationSeconds] int NULL,
        CONSTRAINT [PK_LiveAttendances] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LiveAttendance_Duration] CHECK ([DurationSeconds] >= 0),
        CONSTRAINT [FK_LiveAttendances_LiveSessions_LiveSessionId] FOREIGN KEY ([LiveSessionId]) REFERENCES [live].[LiveSessions] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_LiveAttendances_StudentProfiles_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [profiles].[StudentProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE TABLE [xact].[XactAttempts] (
        [Id] uniqueidentifier NOT NULL,
        [ExamId] uniqueidentifier NOT NULL,
        [StudentId] uniqueidentifier NOT NULL,
        [StartedAtUtc] datetimeoffset NOT NULL,
        [DeadlineAtUtc] datetimeoffset NOT NULL,
        [SubmittedAtUtc] datetimeoffset NULL,
        [Status] nvarchar(50) NOT NULL,
        [Score] decimal(5,2) NULL,
        [CorrectCount] int NOT NULL,
        [IncorrectCount] int NOT NULL,
        [UnansweredCount] int NOT NULL,
        CONSTRAINT [PK_XactAttempts] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_XactAttempts_Counts] CHECK ([CorrectCount] >= 0 AND [IncorrectCount] >= 0 AND [UnansweredCount] >= 0),
        CONSTRAINT [FK_XactAttempts_StudentProfiles_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [profiles].[StudentProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_XactAttempts_XactExams_ExamId] FOREIGN KEY ([ExamId]) REFERENCES [xact].[XactExams] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE TABLE [xact].[XactExamQuestions] (
        [Id] uniqueidentifier NOT NULL,
        [ExamId] uniqueidentifier NOT NULL,
        [ExternalQuestionSourceId] uniqueidentifier NOT NULL,
        [ExternalQuestionId] nvarchar(100) NOT NULL,
        [Position] int NOT NULL,
        [PermittedSnapshotReference] nvarchar(500) NULL,
        CONSTRAINT [PK_XactExamQuestions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_XactExamQuestions_ExternalQuestionSources_ExternalQuestionSourceId] FOREIGN KEY ([ExternalQuestionSourceId]) REFERENCES [xact].[ExternalQuestionSources] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_XactExamQuestions_XactExams_ExamId] FOREIGN KEY ([ExamId]) REFERENCES [xact].[XactExams] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE TABLE [xact].[XactAttemptAnswers] (
        [Id] uniqueidentifier NOT NULL,
        [AttemptId] uniqueidentifier NOT NULL,
        [ExamQuestionId] uniqueidentifier NOT NULL,
        [SelectedOption] nvarchar(50) NULL,
        [SavedAtUtc] datetimeoffset NOT NULL,
        [IsCorrect] bit NULL,
        CONSTRAINT [PK_XactAttemptAnswers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_XactAttemptAnswers_XactAttempts_AttemptId] FOREIGN KEY ([AttemptId]) REFERENCES [xact].[XactAttempts] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_XactAttemptAnswers_XactExamQuestions_ExamQuestionId] FOREIGN KEY ([ExamQuestionId]) REFERENCES [xact].[XactExamQuestions] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ExternalQuestionSources_ProviderCode] ON [xact].[ExternalQuestionSources] ([ProviderCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_LiveAttendances_LiveSessionId_StudentId] ON [live].[LiveAttendances] ([LiveSessionId], [StudentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_LiveAttendances_StudentId] ON [live].[LiveAttendances] ([StudentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_LiveSessions_BatchId_Status_ScheduledStartAtUtc] ON [live].[LiveSessions] ([BatchId], [Status], [ScheduledStartAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_LiveSessions_ProviderSessionId] ON [live].[LiveSessions] ([ProviderSessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE UNIQUE INDEX [IX_XactAttemptAnswers_AttemptId_ExamQuestionId] ON [xact].[XactAttemptAnswers] ([AttemptId], [ExamQuestionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_XactAttemptAnswers_ExamQuestionId] ON [xact].[XactAttemptAnswers] ([ExamQuestionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_XactAttempts_ExamId_StudentId_Status] ON [xact].[XactAttempts] ([ExamId], [StudentId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_XactAttempts_StudentId] ON [xact].[XactAttempts] ([StudentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE UNIQUE INDEX [IX_XactExamQuestions_ExamId_ExternalQuestionSourceId_ExternalQuestionId] ON [xact].[XactExamQuestions] ([ExamId], [ExternalQuestionSourceId], [ExternalQuestionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE UNIQUE INDEX [IX_XactExamQuestions_ExamId_Position] ON [xact].[XactExamQuestions] ([ExamId], [Position]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_XactExamQuestions_ExternalQuestionSourceId] ON [xact].[XactExamQuestions] ([ExternalQuestionSourceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_XactExams_OwnerTeacherId] ON [xact].[XactExams] ([OwnerTeacherId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    CREATE INDEX [IX_XactExams_SubjectId_Status] ON [xact].[XactExams] ([SubjectId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123074233_M004_LiveSessionsAndXact'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123074233_M004_LiveSessionsAndXact', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    IF SCHEMA_ID(N'audit') IS NULL EXEC(N'CREATE SCHEMA [audit];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    IF SCHEMA_ID(N'community') IS NULL EXEC(N'CREATE SCHEMA [community];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    IF SCHEMA_ID(N'notifications') IS NULL EXEC(N'CREATE SCHEMA [notifications];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    IF SCHEMA_ID(N'safeguarding') IS NULL EXEC(N'CREATE SCHEMA [safeguarding];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [audit].[AuditLogs] (
        [Id] uniqueidentifier NOT NULL,
        [ActorUserId] uniqueidentifier NULL,
        [ActionType] nvarchar(100) NOT NULL,
        [EntityType] nvarchar(100) NOT NULL,
        [EntityId] nvarchar(100) NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [BeforeData] nvarchar(max) NULL,
        [AfterData] nvarchar(max) NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [CorrelationId] nvarchar(100) NULL,
        [IpAddress] nvarchar(50) NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AuditLogs_Users_ActorUserId] FOREIGN KEY ([ActorUserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [community].[ForumPosts] (
        [Id] uniqueidentifier NOT NULL,
        [SubjectId] uniqueidentifier NOT NULL,
        [AuthorUserId] uniqueidentifier NOT NULL,
        [Title] nvarchar(300) NOT NULL,
        [Content] nvarchar(max) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_ForumPosts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ForumPosts_Subjects_SubjectId] FOREIGN KEY ([SubjectId]) REFERENCES [catalog].[Subjects] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ForumPosts_Users_AuthorUserId] FOREIGN KEY ([AuthorUserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [notifications].[Notifications] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Type] nvarchar(100) NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Message] nvarchar(1000) NOT NULL,
        [RelatedEntityType] nvarchar(100) NULL,
        [RelatedEntityId] uniqueidentifier NULL,
        [IsRead] bit NOT NULL DEFAULT CAST(0 AS bit),
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [ReadAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Notifications_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [safeguarding].[SupportCases] (
        [Id] uniqueidentifier NOT NULL,
        [ReporterUserId] uniqueidentifier NOT NULL,
        [CaseType] nvarchar(50) NOT NULL,
        [Priority] nvarchar(50) NOT NULL,
        [Subject] nvarchar(300) NOT NULL,
        [Description] nvarchar(4000) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [AssignedAdminId] uniqueidentifier NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        [ResolvedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_SupportCases] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SupportCases_Users_AssignedAdminId] FOREIGN KEY ([AssignedAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_SupportCases_Users_ReporterUserId] FOREIGN KEY ([ReporterUserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [xact].[XactAssignments] (
        [Id] uniqueidentifier NOT NULL,
        [ExamId] uniqueidentifier NOT NULL,
        [TeacherProfileId] uniqueidentifier NOT NULL,
        [BatchId] uniqueidentifier NULL,
        [AssignedAtUtc] datetimeoffset NOT NULL,
        [DueAtUtc] datetimeoffset NULL,
        [Status] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_XactAssignments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_XactAssignments_ClassBatches_BatchId] FOREIGN KEY ([BatchId]) REFERENCES [classes].[ClassBatches] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_XactAssignments_TeacherProfiles_TeacherProfileId] FOREIGN KEY ([TeacherProfileId]) REFERENCES [profiles].[TeacherProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_XactAssignments_XactExams_ExamId] FOREIGN KEY ([ExamId]) REFERENCES [xact].[XactExams] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [community].[ForumComments] (
        [Id] uniqueidentifier NOT NULL,
        [ForumPostId] uniqueidentifier NOT NULL,
        [AuthorUserId] uniqueidentifier NOT NULL,
        [ParentCommentId] uniqueidentifier NULL,
        [Content] nvarchar(max) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [UpdatedAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_ForumComments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ForumComments_ForumComments_ParentCommentId] FOREIGN KEY ([ParentCommentId]) REFERENCES [community].[ForumComments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ForumComments_ForumPosts_ForumPostId] FOREIGN KEY ([ForumPostId]) REFERENCES [community].[ForumPosts] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ForumComments_Users_AuthorUserId] FOREIGN KEY ([AuthorUserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [safeguarding].[SupportCaseActions] (
        [Id] uniqueidentifier NOT NULL,
        [SupportCaseId] uniqueidentifier NOT NULL,
        [ActorUserId] uniqueidentifier NOT NULL,
        [ActionType] nvarchar(100) NOT NULL,
        [Notes] nvarchar(2000) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_SupportCaseActions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SupportCaseActions_SupportCases_SupportCaseId] FOREIGN KEY ([SupportCaseId]) REFERENCES [safeguarding].[SupportCases] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_SupportCaseActions_Users_ActorUserId] FOREIGN KEY ([ActorUserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [xact].[XactAssignmentStudents] (
        [Id] uniqueidentifier NOT NULL,
        [AssignmentId] uniqueidentifier NOT NULL,
        [StudentId] uniqueidentifier NOT NULL,
        [AssignedAtUtc] datetimeoffset NOT NULL,
        [CompletedAtUtc] datetimeoffset NULL,
        [AttemptId] uniqueidentifier NULL,
        CONSTRAINT [PK_XactAssignmentStudents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_XactAssignmentStudents_StudentProfiles_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [profiles].[StudentProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_XactAssignmentStudents_XactAssignments_AssignmentId] FOREIGN KEY ([AssignmentId]) REFERENCES [xact].[XactAssignments] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_XactAssignmentStudents_XactAttempts_AttemptId] FOREIGN KEY ([AttemptId]) REFERENCES [xact].[XactAttempts] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE TABLE [community].[ForumReports] (
        [Id] uniqueidentifier NOT NULL,
        [ReportedByUserId] uniqueidentifier NOT NULL,
        [ForumPostId] uniqueidentifier NULL,
        [ForumPostId1] uniqueidentifier NULL,
        [ForumCommentId] uniqueidentifier NULL,
        [ForumCommentId1] uniqueidentifier NULL,
        [Reason] nvarchar(1000) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [ReviewedByAdminId] uniqueidentifier NULL,
        [ReviewedAtUtc] datetimeoffset NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_ForumReports] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ForumReports_Target] CHECK (([ForumPostId] IS NOT NULL AND [ForumCommentId] IS NULL) OR ([ForumPostId] IS NULL AND [ForumCommentId] IS NOT NULL)),
        CONSTRAINT [FK_ForumReports_ForumComments_ForumCommentId] FOREIGN KEY ([ForumCommentId]) REFERENCES [community].[ForumComments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ForumReports_ForumComments_ForumCommentId1] FOREIGN KEY ([ForumCommentId1]) REFERENCES [community].[ForumComments] ([Id]),
        CONSTRAINT [FK_ForumReports_ForumPosts_ForumPostId] FOREIGN KEY ([ForumPostId]) REFERENCES [community].[ForumPosts] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ForumReports_ForumPosts_ForumPostId1] FOREIGN KEY ([ForumPostId1]) REFERENCES [community].[ForumPosts] ([Id]),
        CONSTRAINT [FK_ForumReports_Users_ReportedByUserId] FOREIGN KEY ([ReportedByUserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ForumReports_Users_ReviewedByAdminId] FOREIGN KEY ([ReviewedByAdminId]) REFERENCES [identity].[Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_ActorUserId_CreatedAtUtc] ON [audit].[AuditLogs] ([ActorUserId], [CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_CreatedAtUtc] ON [audit].[AuditLogs] ([CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EntityType_EntityId] ON [audit].[AuditLogs] ([EntityType], [EntityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumComments_AuthorUserId] ON [community].[ForumComments] ([AuthorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumComments_ForumPostId_Status] ON [community].[ForumComments] ([ForumPostId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumComments_ParentCommentId] ON [community].[ForumComments] ([ParentCommentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumPosts_AuthorUserId] ON [community].[ForumPosts] ([AuthorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumPosts_SubjectId_Status_CreatedAtUtc] ON [community].[ForumPosts] ([SubjectId], [Status], [CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumReports_ForumCommentId_Status] ON [community].[ForumReports] ([ForumCommentId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumReports_ForumCommentId1] ON [community].[ForumReports] ([ForumCommentId1]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumReports_ForumPostId_Status] ON [community].[ForumReports] ([ForumPostId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumReports_ForumPostId1] ON [community].[ForumReports] ([ForumPostId1]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumReports_ReportedByUserId] ON [community].[ForumReports] ([ReportedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_ForumReports_ReviewedByAdminId] ON [community].[ForumReports] ([ReviewedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_Notifications_CreatedAtUtc] ON [notifications].[Notifications] ([CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_Notifications_UserId_IsRead_CreatedAtUtc] ON [notifications].[Notifications] ([UserId], [IsRead], [CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_SupportCaseActions_ActorUserId] ON [safeguarding].[SupportCaseActions] ([ActorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_SupportCaseActions_SupportCaseId] ON [safeguarding].[SupportCaseActions] ([SupportCaseId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_SupportCases_AssignedAdminId] ON [safeguarding].[SupportCases] ([AssignedAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_SupportCases_ReporterUserId] ON [safeguarding].[SupportCases] ([ReporterUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_SupportCases_Status_Priority_CaseType] ON [safeguarding].[SupportCases] ([Status], [Priority], [CaseType]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_XactAssignments_BatchId] ON [xact].[XactAssignments] ([BatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_XactAssignments_ExamId] ON [xact].[XactAssignments] ([ExamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_XactAssignments_TeacherProfileId_ExamId] ON [xact].[XactAssignments] ([TeacherProfileId], [ExamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE UNIQUE INDEX [IX_XactAssignmentStudents_AssignmentId_StudentId] ON [xact].[XactAssignmentStudents] ([AssignmentId], [StudentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_XactAssignmentStudents_AttemptId] ON [xact].[XactAssignmentStudents] ([AttemptId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    CREATE INDEX [IX_XactAssignmentStudents_StudentId] ON [xact].[XactAssignmentStudents] ([StudentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123075602_M005_AssignmentsNotificationsAndOperations'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123075602_M005_AssignmentsNotificationsAndOperations', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    ALTER TABLE [community].[ForumReports] DROP CONSTRAINT [FK_ForumReports_ForumComments_ForumCommentId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    ALTER TABLE [community].[ForumReports] DROP CONSTRAINT [FK_ForumReports_ForumComments_ForumCommentId1];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    ALTER TABLE [community].[ForumReports] DROP CONSTRAINT [FK_ForumReports_ForumPosts_ForumPostId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    ALTER TABLE [community].[ForumReports] DROP CONSTRAINT [FK_ForumReports_ForumPosts_ForumPostId1];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    DROP INDEX [IX_ForumReports_ForumCommentId1] ON [community].[ForumReports];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    DROP INDEX [IX_ForumReports_ForumPostId1] ON [community].[ForumReports];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[community].[ForumReports]') AND [c].[name] = N'ForumCommentId1');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [community].[ForumReports] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [community].[ForumReports] DROP COLUMN [ForumCommentId1];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[community].[ForumReports]') AND [c].[name] = N'ForumPostId1');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [community].[ForumReports] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [community].[ForumReports] DROP COLUMN [ForumPostId1];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    ALTER TABLE [community].[ForumReports] ADD CONSTRAINT [FK_ForumReports_ForumComments_ForumCommentId] FOREIGN KEY ([ForumCommentId]) REFERENCES [community].[ForumComments] ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    ALTER TABLE [community].[ForumReports] ADD CONSTRAINT [FK_ForumReports_ForumPosts_ForumPostId] FOREIGN KEY ([ForumPostId]) REFERENCES [community].[ForumPosts] ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123082828_M006_RetainHistoryAndFixForumReportRelationships', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [community].[ForumComments] DROP CONSTRAINT [FK_ForumComments_ForumPosts_ForumPostId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [community].[ForumReports] DROP CONSTRAINT [FK_ForumReports_ForumComments_ForumCommentId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [community].[ForumReports] DROP CONSTRAINT [FK_ForumReports_ForumPosts_ForumPostId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [safeguarding].[SupportCaseActions] DROP CONSTRAINT [FK_SupportCaseActions_SupportCases_SupportCaseId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [xact].[XactAssignmentStudents] DROP CONSTRAINT [FK_XactAssignmentStudents_XactAssignments_AssignmentId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [xact].[XactAttemptAnswers] DROP CONSTRAINT [FK_XactAttemptAnswers_XactAttempts_AttemptId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [xact].[XactExamQuestions] DROP CONSTRAINT [FK_XactExamQuestions_XactExams_ExamId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [community].[ForumComments] ADD CONSTRAINT [FK_ForumComments_ForumPosts_ForumPostId] FOREIGN KEY ([ForumPostId]) REFERENCES [community].[ForumPosts] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [community].[ForumReports] ADD CONSTRAINT [FK_ForumReports_ForumComments_ForumCommentId] FOREIGN KEY ([ForumCommentId]) REFERENCES [community].[ForumComments] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [community].[ForumReports] ADD CONSTRAINT [FK_ForumReports_ForumPosts_ForumPostId] FOREIGN KEY ([ForumPostId]) REFERENCES [community].[ForumPosts] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [safeguarding].[SupportCaseActions] ADD CONSTRAINT [FK_SupportCaseActions_SupportCases_SupportCaseId] FOREIGN KEY ([SupportCaseId]) REFERENCES [safeguarding].[SupportCases] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [xact].[XactAssignmentStudents] ADD CONSTRAINT [FK_XactAssignmentStudents_XactAssignments_AssignmentId] FOREIGN KEY ([AssignmentId]) REFERENCES [xact].[XactAssignments] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [xact].[XactAttemptAnswers] ADD CONSTRAINT [FK_XactAttemptAnswers_XactAttempts_AttemptId] FOREIGN KEY ([AttemptId]) REFERENCES [xact].[XactAttempts] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    ALTER TABLE [xact].[XactExamQuestions] ADD CONSTRAINT [FK_XactExamQuestions_XactExams_ExamId] FOREIGN KEY ([ExamId]) REFERENCES [xact].[XactExams] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123083010_M007_RetainAssessmentAndSafeguardingHistory', N'10.0.15');
END;

COMMIT;
GO

