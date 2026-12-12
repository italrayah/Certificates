/*
    Certificates portal - step 2 of 2: create the tables.

    Run in SQL Server Management Studio once the empty database exists (the admin creates it with 01_CreateDatabase.sql),
    connected with a login that can create tables in it (the portal's SQL login is fine).
    If the database has a different name, change it on the USE line below.
    Safe to run more than once: it skips anything that already exists.
    (The portal can also create these tables itself on first start; running this script first is the safe choice.)
*/
USE [TrainingCertificates];
GO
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
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE TABLE [CertificateTypes] (
        [Id] int NOT NULL IDENTITY,
        [NameEn] nvarchar(200) NOT NULL,
        [NameAr] nvarchar(200) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_CertificateTypes] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE TABLE [NumberCounters] (
        [Name] varchar(50) NOT NULL,
        [NextValue] int NOT NULL,
        CONSTRAINT [PK_NumberCounters] PRIMARY KEY ([Name])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] int NOT NULL IDENTITY,
        [UserName] nvarchar(100) NOT NULL,
        [DisplayName] nvarchar(150) NOT NULL,
        [PasswordHash] nvarchar(500) NOT NULL,
        [IsAdmin] bit NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [LastLoginUtc] datetime2 NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE TABLE [ImportBatches] (
        [Id] int NOT NULL IDENTITY,
        [FileName] nvarchar(260) NOT NULL,
        [CertificateTypeId] int NOT NULL,
        [Count] int NOT NULL,
        [FirstNumber] nvarchar(30) NOT NULL,
        [LastNumber] nvarchar(30) NOT NULL,
        [CreatedUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [CreatedByUserId] int NOT NULL,
        CONSTRAINT [PK_ImportBatches] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ImportBatches_CertificateTypes_CertificateTypeId] FOREIGN KEY ([CertificateTypeId]) REFERENCES [CertificateTypes] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ImportBatches_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE TABLE [Certificates] (
        [Id] int NOT NULL IDENTITY,
        [Serial] int NOT NULL,
        [Number] nvarchar(30) NOT NULL,
        [VerifyCode] varchar(32) NOT NULL,
        [CertificateTypeId] int NOT NULL,
        [CourseNameEn] nvarchar(200) NOT NULL,
        [CourseNameAr] nvarchar(200) NOT NULL,
        [PersonName] nvarchar(150) NOT NULL,
        [QatarId] varchar(20) NOT NULL,
        [Nationality] nvarchar(100) NOT NULL,
        [IssueDate] date NOT NULL,
        [CreatedUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [CreatedByUserId] int NOT NULL,
        [ImportBatchId] int NULL,
        [IsRevoked] bit NOT NULL,
        [RevokedUtc] datetime2 NULL,
        [RevokedByUserId] int NULL,
        [RevokeReason] nvarchar(500) NULL,
        CONSTRAINT [PK_Certificates] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Certificates_CertificateTypes_CertificateTypeId] FOREIGN KEY ([CertificateTypeId]) REFERENCES [CertificateTypes] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Certificates_ImportBatches_ImportBatchId] FOREIGN KEY ([ImportBatchId]) REFERENCES [ImportBatches] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Certificates_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Certificates_Users_RevokedByUserId] FOREIGN KEY ([RevokedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Name', N'NextValue') AND [object_id] = OBJECT_ID(N'[NumberCounters]'))
        SET IDENTITY_INSERT [NumberCounters] ON;
    EXEC(N'INSERT INTO [NumberCounters] ([Name], [NextValue])
    VALUES (''Certificate'', 1)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Name', N'NextValue') AND [object_id] = OBJECT_ID(N'[NumberCounters]'))
        SET IDENTITY_INSERT [NumberCounters] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Certificates_CertificateTypeId] ON [Certificates] ([CertificateTypeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Certificates_CreatedByUserId] ON [Certificates] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Certificates_ImportBatchId] ON [Certificates] ([ImportBatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Certificates_Number] ON [Certificates] ([Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Certificates_QatarId] ON [Certificates] ([QatarId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Certificates_RevokedByUserId] ON [Certificates] ([RevokedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Certificates_Serial] ON [Certificates] ([Serial]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Certificates_VerifyCode] ON [Certificates] ([VerifyCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CertificateTypes_NameEn] ON [CertificateTypes] ([NameEn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ImportBatches_CertificateTypeId] ON [ImportBatches] ([CertificateTypeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ImportBatches_CreatedByUserId] ON [ImportBatches] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_UserName] ON [Users] ([UserName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206053901_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206053901_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    CREATE TABLE [MailOuts] (
        [Id] int NOT NULL IDENTITY,
        [Token] varchar(40) NOT NULL,
        [ToAddress] nvarchar(254) NOT NULL,
        [CertificateCount] int NOT NULL,
        [LinkBaseUrl] nvarchar(300) NOT NULL,
        [ImportBatchId] int NULL,
        [CreatedUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [CreatedByUserId] int NOT NULL,
        [Status] int NOT NULL,
        [Attempts] int NOT NULL,
        [NextAttemptUtc] datetime2 NULL,
        [SentUtc] datetime2 NULL,
        [LastError] nvarchar(500) NULL,
        [OpenCount] int NOT NULL,
        [LastOpenedUtc] datetime2 NULL,
        CONSTRAINT [PK_MailOuts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MailOuts_ImportBatches_ImportBatchId] FOREIGN KEY ([ImportBatchId]) REFERENCES [ImportBatches] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MailOuts_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    CREATE TABLE [MailOutItems] (
        [MailOutId] int NOT NULL,
        [CertificateId] int NOT NULL,
        CONSTRAINT [PK_MailOutItems] PRIMARY KEY ([MailOutId], [CertificateId]),
        CONSTRAINT [FK_MailOutItems_Certificates_CertificateId] FOREIGN KEY ([CertificateId]) REFERENCES [Certificates] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MailOutItems_MailOuts_MailOutId] FOREIGN KEY ([MailOutId]) REFERENCES [MailOuts] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    CREATE INDEX [IX_MailOutItems_CertificateId] ON [MailOutItems] ([CertificateId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    CREATE INDEX [IX_MailOuts_CreatedByUserId] ON [MailOuts] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    CREATE INDEX [IX_MailOuts_ImportBatchId] ON [MailOuts] ([ImportBatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    CREATE INDEX [IX_MailOuts_Status_NextAttemptUtc] ON [MailOuts] ([Status], [NextAttemptUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    CREATE UNIQUE INDEX [IX_MailOuts_Token] ON [MailOuts] ([Token]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206081235_EmailSending'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206081235_EmailSending', N'10.0.15');
END;

COMMIT;
GO

-- Training period (From / To) printed on the certificate. Adds two columns to an existing database.
BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207052742_TrainingPeriod'
)
BEGIN
    ALTER TABLE [Certificates] ADD [TrainingFrom] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207052742_TrainingPeriod'
)
BEGIN
    ALTER TABLE [Certificates] ADD [TrainingTo] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207052742_TrainingPeriod'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207052742_TrainingPeriod', N'10.0.15');
END;

COMMIT;
GO

-- Branches (2026-12-10): each branch with its own types, numbers and design; Arabic name on certificates.
-- Everything that exists goes to branch 1 (Al Rayah). The portal applies this itself on start.
BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    DROP INDEX [IX_CertificateTypes_NameEn] ON [CertificateTypes];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    DROP INDEX [IX_Certificates_Serial] ON [Certificates];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [Users] ADD [BranchId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [MailOuts] ADD [BranchId] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [ImportBatches] ADD [BranchId] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [CertificateTypes] ADD [BranchId] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [Certificates] ADD [BranchId] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [Certificates] ADD [PersonNameAr] nvarchar(150) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    CREATE TABLE [Branches] (
        [Id] int NOT NULL IDENTITY,
        [NameEn] nvarchar(150) NOT NULL,
        [NameAr] nvarchar(150) NOT NULL,
        [NumberPrefix] varchar(10) NOT NULL,
        [Design] varchar(40) NOT NULL,
        [CreatedUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_Branches] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CreatedUtc', N'Design', N'NameAr', N'NameEn', N'NumberPrefix') AND [object_id] = OBJECT_ID(N'[Branches]'))
        SET IDENTITY_INSERT [Branches] ON;
    EXEC(N'INSERT INTO [Branches] ([Id], [CreatedUtc], [Design], [NameAr], [NameEn], [NumberPrefix])
    VALUES (1, ''2026-12-10T00:00:00.0000000Z'', ''TemplateB'', N''مدرسة الراية للسواقة'', N''Al Rayah Driving School'', ''RDSC'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CreatedUtc', N'Design', N'NameAr', N'NameEn', N'NumberPrefix') AND [object_id] = OBJECT_ID(N'[Branches]'))
        SET IDENTITY_INSERT [Branches] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    UPDATE [Users] SET [BranchId] = 1 WHERE [IsAdmin] = 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    CREATE INDEX [IX_Users_BranchId] ON [Users] ([BranchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    CREATE INDEX [IX_MailOuts_BranchId] ON [MailOuts] ([BranchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    CREATE INDEX [IX_ImportBatches_BranchId] ON [ImportBatches] ([BranchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CertificateTypes_BranchId_NameEn] ON [CertificateTypes] ([BranchId], [NameEn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Certificates_BranchId_Serial] ON [Certificates] ([BranchId], [Serial]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Branches_NumberPrefix] ON [Branches] ([NumberPrefix]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [Certificates] ADD CONSTRAINT [FK_Certificates_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [CertificateTypes] ADD CONSTRAINT [FK_CertificateTypes_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [ImportBatches] ADD CONSTRAINT [FK_ImportBatches_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [MailOuts] ADD CONSTRAINT [FK_MailOuts_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    ALTER TABLE [Users] ADD CONSTRAINT [FK_Users_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210081326_Branches'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210081326_Branches', N'10.0.15');
END;

COMMIT;
GO

-- Course details (2026-12-10): optional detail lines per certificate type (printed by the Dallah design).
BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210084859_CourseDetails'
)
BEGIN
    ALTER TABLE [CertificateTypes] ADD [DetailsAr] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210084859_CourseDetails'
)
BEGIN
    ALTER TABLE [CertificateTypes] ADD [DetailsEn] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210084859_CourseDetails'
)
BEGIN
    ALTER TABLE [Certificates] ADD [CourseDetailsAr] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210084859_CourseDetails'
)
BEGIN
    ALTER TABLE [Certificates] ADD [CourseDetailsEn] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210084859_CourseDetails'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210084859_CourseDetails', N'10.0.15');
END;

COMMIT;
GO

-- Course-code numbering (2026-12-12): a branch can number DDA/DRTP/2026/A0001 (prefix / course code / year /
-- letter + 4 digits). Adds the branch's number format (Plain for every existing branch) and a course code per type.
BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212085032_CourseCodeNumbering'
)
BEGIN
    ALTER TABLE [CertificateTypes] ADD [NumberCode] varchar(8) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212085032_CourseCodeNumbering'
)
BEGIN
    ALTER TABLE [Branches] ADD [NumberStyle] varchar(20) NOT NULL DEFAULT 'Plain';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212085032_CourseCodeNumbering'
)
BEGIN
    EXEC(N'UPDATE [Branches] SET [NumberStyle] = ''Plain''
    WHERE [Id] = 1;
    SELECT @@ROWCOUNT');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212085032_CourseCodeNumbering'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212085032_CourseCodeNumbering', N'10.0.15');
END;

COMMIT;
GO
