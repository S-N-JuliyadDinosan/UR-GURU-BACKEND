"""Generate the reviewed v1.2 EF model from the committed v1.1 DBML plus PNG deltas.

The v1.2 PNG adds StudentSubject and DemoVideo, removes TrialBooking and
Enrollment.TrialId. Keep the generated source reviewable; do not run on a DB.
"""
from collections import Counter, defaultdict
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[1]
source = subprocess.check_output(
    ['git', 'show', 'HEAD:docs/Database/UR_GURU_Complete_ERD_v1.1.dbml'],
    cwd=ROOT, text=True, encoding='utf-8')
source = re.sub(r'(?ms)^Table TrialBooking \{.*?^\}\n+', '', source)
source = re.sub(r'^  TrialId uniqueidentifier.*\n', '', source, flags=re.M)
source = '\n'.join(line for line in source.splitlines() if 'Ref:' not in line or 'TrialBooking.' not in line and '.TrialId' not in line)
source += '''
Table StudentSubject {
  StudentSubjectId uniqueidentifier [pk, not null]
  StudentId uniqueidentifier
  SubjectId uniqueidentifier
  AcademicYear smallint
  SelectedAt datetime2
  Status nvarchar(24)
  CreatedAt datetime2
}

Table DemoVideo {
  DemoVideoId uniqueidentifier [pk, not null]
  ClassId uniqueidentifier
  MediaAssetId uniqueidentifier
  ReviewerUserId uniqueidentifier
  Title nvarchar(200)
  MediumCode nvarchar(8)
  ReviewStatus nvarchar(24)
  DurationSeconds int
  CreatedAt datetime2
  PublishedAt datetime2
  UpdatedAt datetime2
}

Ref: StudentProfile.StudentId < StudentSubject.StudentId
Ref: Subject.SubjectId < StudentSubject.SubjectId
Ref: ClassOffering.ClassId < DemoVideo.ClassId
Ref: MediaAsset.MediaAssetId < DemoVideo.MediaAssetId
Ref: UserAccount.UserId < DemoVideo.ReviewerUserId
'''
# The v1.2 image labels these SQL columns DATETIME (v1.1 used datetime2).
source = re.sub(r'\bdatetime2\b', 'datetime', source)
owners = {}
groups = {
 'Identity':'UserAccount Role UserRole',
 'Profiles':'StudentProfile GuardianContact TeacherProfile TeacherVerification TeacherSubject IdentityCheck StudentSubject',
 'Catalog':'Stream Subject StreamSubject SyllabusVersion Topic CatalogTranslation',
 'Classes':'ClassOffering ClassBatch ClassSchedule SeatHold Enrollment Attendance DemoVideo',
 'LiveSessions':'LiveSession',
 'LearningResources':'LearningResource ResourceVersion',
 'QuestionBank':'PaperSource QuestionConcept CanonicalOption QuestionTranslation TranslatedOption QuestionMedia AnswerKeyVersion ExplanationText ContentReviewEvent',
 'Assessment':'MockPreset MockExam MockExamTopic MockExamItem ExamAttempt AttemptAnswer ExamResult TeacherPaper TeacherPaperVersion TeacherPaperItem Assignment AssignmentRecipient',
 'Media':'MediaAsset ExplanationVideo',
 'Commerce':'Offer OfferClassBatch XactPackage OfferXactPackage OrderHeader OrderItem PaymentAttempt PaymentWebhookEvent Entitlement Refund LedgerTransaction LedgerEntry',
 'Payouts':'TeacherEarning PayoutBatch PayoutItem',
 'Notifications':'Notification NotificationDelivery OutboxMessage',
 'Safeguarding':'ConsentRecord SafetyReport SafetyCaseEvent',
 'AuditReporting':'AuditEvent'}
for module, names in groups.items():
    for name in names.split():
        assert name not in owners
        owners[name] = module
blocks = dict(re.findall(r'(?ms)^Table (\w+) \{(.*?)^\}', source))
assert set(blocks) == set(owners)
field_rx = re.compile(r'^  (\w+)\s+([a-z0-9]+(?:\([^)]*\))?)(?: \[([^]]+)\])?', re.M)
fields = {name: field_rx.findall(body) for name, body in blocks.items()}
assert len(blocks) == 71 and sum(map(len, fields.values())) == 703
refs = re.findall(r'^Ref: (\w+)\.(\w+) < (\w+)\.(\w+)', source, re.M)
assert len(refs) == 133, len(refs)
assert all(any(f[0] == dst_col for f in fields[dst]) for _, _, dst, dst_col in refs)
(ROOT/'docs/Database/UR_GURU_Complete_ERD_v1.2_Reconciled.dbml').write_text(source, encoding='utf-8')

def cstype(typ, required):
    base = {'uniqueidentifier':'Guid','smallint':'short','int':'int','bigint':'long',
            'tinyint':'byte','bit':'bool','datetime':'DateTime','date':'DateOnly',
            'time':'TimeOnly'}.get(typ)
    if base is None:
        base = 'decimal' if typ.startswith('decimal(') else 'string'
    return base if required else base+'?'

for module in groups:
    base = ROOT/'src/Modules'/module
    ns = f'URGuru.Modules.{module}'
    own = [t for t in blocks if owners[t] == module]
    for table in own:
        props = []
        for name, typ, attrs in fields[table]:
            props.append(f'    public {cstype(typ, "pk" in attrs or "not null" in attrs)} {name} {{ get; set; }}')
        p = base/'Domain/Entities'/f'{table}.cs'
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(f'namespace {ns}.Domain.Entities;\n\npublic sealed class {table}\n{{\n'+'\n'.join(props)+'\n}\n',encoding='utf-8')

        cfg = [f'using Microsoft.EntityFrameworkCore;','using Microsoft.EntityFrameworkCore.Metadata.Builders;',
               f'using {ns}.Domain.Entities;','',f'namespace {ns}.Infrastructure.Persistence.Configurations;',
               '',f'internal sealed class {table}Configuration : IEntityTypeConfiguration<{table}>',
               '{',f'    public void Configure(EntityTypeBuilder<{table}> b)','    {',
               f'        b.ToTable("{table}", "{module.lower()}");']
        pk = [name for name, _, attrs in fields[table] if 'pk' in attrs]
        assert len(pk) == 1, table
        cfg += [f'        b.HasKey(e => e.{pk[0]});',f'        b.Property(e => e.{pk[0]}).ValueGeneratedNever();']
        for name, typ, attrs in fields[table]:
            cfg.append(f'        b.Property(e => e.{name}).HasColumnType("{typ}");')
            if 'unique' in attrs:
                cfg.append(f'        b.HasIndex(e => e.{name}).IsUnique();')
        for index_cols, index_attrs in re.findall(r'\(([^)]+)\) \[([^]]+)\]', re.search(r'indexes \{(.*?)\}', blocks[table], re.S).group(1)) if 'indexes {' in blocks[table] else []:
            cols = [x.strip() for x in index_cols.split(',')]
            cfg.append('        b.HasIndex(e => new { '+', '.join('e.'+x for x in cols)+' })'+('.IsUnique()' if 'unique' in index_attrs else '')+';')
        for src, src_col, dst, dst_col in refs:
            if dst == table and owners[src] == module:
                cfg.append(f'        b.HasOne<{src}>().WithMany().HasForeignKey(e => e.{dst_col}).OnDelete(DeleteBehavior.NoAction);')
        cfg += ['    }','}']
        p = base/'Infrastructure/Persistence/Configurations'/f'{table}Configuration.cs'
        p.parent.mkdir(parents=True, exist_ok=True)
        cfg_text = '\n'.join(cfg)+'\n'
        if '<Stream>' in cfg_text:
            cfg_text = f'using Stream = URGuru.Modules.Catalog.Domain.Entities.Stream;\n'+cfg_text
        p.write_text(cfg_text,encoding='utf-8')
    context = [f'using Microsoft.EntityFrameworkCore;',f'using {ns}.Domain.Entities;',
               f'using {ns}.Infrastructure.Persistence.Configurations;','',
               f'namespace {ns}.Infrastructure.Persistence;','',
               f'public sealed class {module}DbContext(DbContextOptions<{module}DbContext> options) : DbContext(options)',
               '{']
    context += [f'    public DbSet<{t}> {t} => Set<{t}>();' for t in own]
    context += ['', '    protected override void OnModelCreating(ModelBuilder modelBuilder)', '    {',
                f'        modelBuilder.HasDefaultSchema("{module.lower()}");']
    context += [f'        modelBuilder.ApplyConfiguration(new {t}Configuration());' for t in own]
    context += ['    }','}']
    p = base/'Infrastructure/Persistence'/f'{module}DbContext.cs'
    context_text = '\n'.join(context)+'\n'
    if module == 'Catalog':
        context_text = 'using Stream = URGuru.Modules.Catalog.Domain.Entities.Stream;\n'+context_text
    p.write_text(context_text,encoding='utf-8')
    p = base/f'{module}Module.cs'
    existing = subprocess.check_output(['git','show',f'HEAD:src/Modules/{module}/{module}Module.cs'],cwd=ROOT,text=True,encoding='utf-8')
    existing = 'using Microsoft.Extensions.Configuration;\nusing Microsoft.EntityFrameworkCore;\nusing '+ns+'.Infrastructure.Persistence;\n'+existing
    existing = existing.replace(f'        services.AddSingleton(new ModuleInfo(',f'''        services.AddDbContext<{module}DbContext>((provider, options) =>
        {{
            var connection = provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()
                .GetConnectionString("SqlServer");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:SqlServer is required.");
            options.UseSqlServer(connection, sql =>
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "{module.lower()}"));
        }});
        services.AddSingleton(new ModuleInfo(''')
    p.write_text(existing,encoding='utf-8')
    factory = f'''using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace {ns}.Infrastructure.Persistence;

public sealed class {module}DbContextFactory : IDesignTimeDbContextFactory<{module}DbContext>
{{
    public {module}DbContext CreateDbContext(string[] args)
    {{
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<{module}DbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "{module.lower()}"))
            .Options;
        return new {module}DbContext(options);
    }}
}}
'''
    (base/'Infrastructure/Persistence'/f'{module}DbContextFactory.cs').write_text(factory,encoding='utf-8')
print('Generated', len(blocks),'entities,',sum(map(len,fields.values())),'columns,',len(refs),'FK definitions')
print('Internal FKs',sum(owners[a]==owners[c] for a,_,c,_ in refs),'external FKs',sum(owners[a]!=owners[c] for a,_,c,_ in refs))
