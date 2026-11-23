using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCrossModuleConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: "integration");
            migrationBuilder.AddForeignKey(name: "FK_StudentProfile_UserId_UserAccount", schema: "profiles", table: "StudentProfile", column: "UserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_StudentProfile_StreamId_Stream", schema: "profiles", table: "StudentProfile", column: "StreamId", principalSchema: "catalog", principalTable: "Stream", principalColumn: "StreamId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ConsentRecord_UserId_UserAccount", schema: "safeguarding", table: "ConsentRecord", column: "UserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ConsentRecord_GuardianId_GuardianContact", schema: "safeguarding", table: "ConsentRecord", column: "GuardianId", principalSchema: "profiles", principalTable: "GuardianContact", principalColumn: "GuardianId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherProfile_UserId_UserAccount", schema: "profiles", table: "TeacherProfile", column: "UserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherVerification_ReviewerUserId_UserAccount", schema: "profiles", table: "TeacherVerification", column: "ReviewerUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherSubject_SubjectId_Subject", schema: "profiles", table: "TeacherSubject", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_IdentityCheck_UserId_UserAccount", schema: "profiles", table: "IdentityCheck", column: "UserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_SafetyReport_ReporterUserId_UserAccount", schema: "safeguarding", table: "SafetyReport", column: "ReporterUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_SafetyReport_SubjectUserId_UserAccount", schema: "safeguarding", table: "SafetyReport", column: "SubjectUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_SafetyReport_AssignedToUserId_UserAccount", schema: "safeguarding", table: "SafetyReport", column: "AssignedToUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_SafetyCaseEvent_ActorUserId_UserAccount", schema: "safeguarding", table: "SafetyCaseEvent", column: "ActorUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ClassOffering_TeacherId_TeacherProfile", schema: "classes", table: "ClassOffering", column: "TeacherId", principalSchema: "profiles", principalTable: "TeacherProfile", principalColumn: "TeacherId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ClassOffering_SubjectId_Subject", schema: "classes", table: "ClassOffering", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ClassOffering_SyllabusId_SyllabusVersion", schema: "classes", table: "ClassOffering", column: "SyllabusId", principalSchema: "catalog", principalTable: "SyllabusVersion", principalColumn: "SyllabusId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_LiveSession_BatchId_ClassBatch", schema: "livesessions", table: "LiveSession", column: "BatchId", principalSchema: "classes", principalTable: "ClassBatch", principalColumn: "BatchId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_SeatHold_StudentId_StudentProfile", schema: "classes", table: "SeatHold", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_SeatHold_OrderId_OrderHeader", schema: "classes", table: "SeatHold", column: "OrderId", principalSchema: "commerce", principalTable: "OrderHeader", principalColumn: "OrderId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Enrollment_StudentId_StudentProfile", schema: "classes", table: "Enrollment", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Enrollment_EntitlementId_Entitlement", schema: "classes", table: "Enrollment", column: "EntitlementId", principalSchema: "commerce", principalTable: "Entitlement", principalColumn: "EntitlementId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Attendance_SessionId_LiveSession", schema: "classes", table: "Attendance", column: "SessionId", principalSchema: "livesessions", principalTable: "LiveSession", principalColumn: "SessionId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Attendance_StudentId_StudentProfile", schema: "classes", table: "Attendance", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_LearningResource_ClassId_ClassOffering", schema: "learningresources", table: "LearningResource", column: "ClassId", principalSchema: "classes", principalTable: "ClassOffering", principalColumn: "ClassId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_LearningResource_OwnerTeacherId_TeacherProfile", schema: "learningresources", table: "LearningResource", column: "OwnerTeacherId", principalSchema: "profiles", principalTable: "TeacherProfile", principalColumn: "TeacherId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ResourceVersion_MediaAssetId_MediaAsset", schema: "learningresources", table: "ResourceVersion", column: "MediaAssetId", principalSchema: "media", principalTable: "MediaAsset", principalColumn: "MediaAssetId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_OfferClassBatch_BatchId_ClassBatch", schema: "commerce", table: "OfferClassBatch", column: "BatchId", principalSchema: "classes", principalTable: "ClassBatch", principalColumn: "BatchId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_OrderHeader_StudentId_StudentProfile", schema: "commerce", table: "OrderHeader", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Entitlement_StudentId_StudentProfile", schema: "commerce", table: "Entitlement", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Refund_ApprovedByUserId_UserAccount", schema: "commerce", table: "Refund", column: "ApprovedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherEarning_EnrollmentId_Enrollment", schema: "payouts", table: "TeacherEarning", column: "EnrollmentId", principalSchema: "classes", principalTable: "Enrollment", principalColumn: "EnrollmentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherEarning_TeacherId_TeacherProfile", schema: "payouts", table: "TeacherEarning", column: "TeacherId", principalSchema: "profiles", principalTable: "TeacherProfile", principalColumn: "TeacherId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_PayoutBatch_ApprovedByUserId_UserAccount", schema: "payouts", table: "PayoutBatch", column: "ApprovedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_PaperSource_SubjectId_Subject", schema: "questionbank", table: "PaperSource", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_QuestionConcept_SyllabusId_SyllabusVersion", schema: "questionbank", table: "QuestionConcept", column: "SyllabusId", principalSchema: "catalog", principalTable: "SyllabusVersion", principalColumn: "SyllabusId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_QuestionConcept_TopicId_Topic", schema: "questionbank", table: "QuestionConcept", column: "TopicId", principalSchema: "catalog", principalTable: "Topic", principalColumn: "TopicId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_QuestionMedia_MediaAssetId_MediaAsset", schema: "questionbank", table: "QuestionMedia", column: "MediaAssetId", principalSchema: "media", principalTable: "MediaAsset", principalColumn: "MediaAssetId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_AnswerKeyVersion_ApprovedByUserId_UserAccount", schema: "questionbank", table: "AnswerKeyVersion", column: "ApprovedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MediaAsset_OwnerUserId_UserAccount", schema: "media", table: "MediaAsset", column: "OwnerUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ExplanationVideo_TranslationId_QuestionTranslation", schema: "media", table: "ExplanationVideo", column: "TranslationId", principalSchema: "questionbank", principalTable: "QuestionTranslation", principalColumn: "TranslationId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ExplanationVideo_SubmittedByTeacherId_TeacherProfile", schema: "media", table: "ExplanationVideo", column: "SubmittedByTeacherId", principalSchema: "profiles", principalTable: "TeacherProfile", principalColumn: "TeacherId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ContentReviewEvent_VideoId_ExplanationVideo", schema: "questionbank", table: "ContentReviewEvent", column: "VideoId", principalSchema: "media", principalTable: "ExplanationVideo", principalColumn: "ExplanationVideoId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ContentReviewEvent_ReviewerUserId_UserAccount", schema: "questionbank", table: "ContentReviewEvent", column: "ReviewerUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MockPreset_SubjectId_Subject", schema: "assessment", table: "MockPreset", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MockExam_StudentId_StudentProfile", schema: "assessment", table: "MockExam", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MockExam_SubjectId_Subject", schema: "assessment", table: "MockExam", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MockExam_PaperSourceId_PaperSource", schema: "assessment", table: "MockExam", column: "PaperSourceId", principalSchema: "questionbank", principalTable: "PaperSource", principalColumn: "PaperSourceId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MockExamTopic_TopicId_Topic", schema: "assessment", table: "MockExamTopic", column: "TopicId", principalSchema: "catalog", principalTable: "Topic", principalColumn: "TopicId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MockExamItem_TranslationId_QuestionTranslation", schema: "assessment", table: "MockExamItem", column: "TranslationId", principalSchema: "questionbank", principalTable: "QuestionTranslation", principalColumn: "TranslationId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_MockExamItem_AnswerKeyId_AnswerKeyVersion", schema: "assessment", table: "MockExamItem", column: "AnswerKeyId", principalSchema: "questionbank", principalTable: "AnswerKeyVersion", principalColumn: "AnswerKeyId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ExamAttempt_StudentId_StudentProfile", schema: "assessment", table: "ExamAttempt", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_AttemptAnswer_CanonicalOptionId_CanonicalOption", schema: "assessment", table: "AttemptAnswer", column: "CanonicalOptionId", principalSchema: "questionbank", principalTable: "CanonicalOption", principalColumn: "CanonicalOptionId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherPaper_TeacherId_TeacherProfile", schema: "assessment", table: "TeacherPaper", column: "TeacherId", principalSchema: "profiles", principalTable: "TeacherProfile", principalColumn: "TeacherId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherPaper_SubjectId_Subject", schema: "assessment", table: "TeacherPaper", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherPaperItem_TranslationId_QuestionTranslation", schema: "assessment", table: "TeacherPaperItem", column: "TranslationId", principalSchema: "questionbank", principalTable: "QuestionTranslation", principalColumn: "TranslationId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherPaperItem_AnswerKeyId_AnswerKeyVersion", schema: "assessment", table: "TeacherPaperItem", column: "AnswerKeyId", principalSchema: "questionbank", principalTable: "AnswerKeyVersion", principalColumn: "AnswerKeyId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Assignment_TeacherId_TeacherProfile", schema: "assessment", table: "Assignment", column: "TeacherId", principalSchema: "profiles", principalTable: "TeacherProfile", principalColumn: "TeacherId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Assignment_BatchId_ClassBatch", schema: "assessment", table: "Assignment", column: "BatchId", principalSchema: "classes", principalTable: "ClassBatch", principalColumn: "BatchId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_AssignmentRecipient_StudentId_StudentProfile", schema: "assessment", table: "AssignmentRecipient", column: "StudentId", principalSchema: "profiles", principalTable: "StudentProfile", principalColumn: "StudentId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Notification_UserId_UserAccount", schema: "notifications", table: "Notification", column: "UserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_AuditEvent_ActorUserId_UserAccount", schema: "auditreporting", table: "AuditEvent", column: "ActorUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ConsentRecord_VerifiedByUserId_UserAccount", schema: "safeguarding", table: "ConsentRecord", column: "VerifiedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Attendance_CorrectedByUserId_UserAccount", schema: "classes", table: "Attendance", column: "CorrectedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_LearningResource_SubjectId_Subject", schema: "learningresources", table: "LearningResource", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_Refund_RequestedByUserId_UserAccount", schema: "commerce", table: "Refund", column: "RequestedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_QuestionTranslation_ApprovedByUserId_UserAccount", schema: "questionbank", table: "QuestionTranslation", column: "ApprovedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ExplanationText_ReviewedByUserId_UserAccount", schema: "questionbank", table: "ExplanationText", column: "ReviewedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_ExplanationVideo_ReviewedByUserId_UserAccount", schema: "media", table: "ExplanationVideo", column: "ReviewedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_TeacherPaperVersion_PublishedByUserId_UserAccount", schema: "assessment", table: "TeacherPaperVersion", column: "PublishedByUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_StudentSubject_SubjectId_Subject", schema: "profiles", table: "StudentSubject", column: "SubjectId", principalSchema: "catalog", principalTable: "Subject", principalColumn: "SubjectId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_DemoVideo_MediaAssetId_MediaAsset", schema: "classes", table: "DemoVideo", column: "MediaAssetId", principalSchema: "media", principalTable: "MediaAsset", principalColumn: "MediaAssetId", onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_DemoVideo_ReviewerUserId_UserAccount", schema: "classes", table: "DemoVideo", column: "ReviewerUserId", principalSchema: "identity", principalTable: "UserAccount", principalColumn: "UserId", onDelete: ReferentialAction.NoAction);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_StudentProfile_UserId_UserAccount", schema: "profiles", table: "StudentProfile");
            migrationBuilder.DropForeignKey(name: "FK_StudentProfile_StreamId_Stream", schema: "profiles", table: "StudentProfile");
            migrationBuilder.DropForeignKey(name: "FK_ConsentRecord_UserId_UserAccount", schema: "safeguarding", table: "ConsentRecord");
            migrationBuilder.DropForeignKey(name: "FK_ConsentRecord_GuardianId_GuardianContact", schema: "safeguarding", table: "ConsentRecord");
            migrationBuilder.DropForeignKey(name: "FK_TeacherProfile_UserId_UserAccount", schema: "profiles", table: "TeacherProfile");
            migrationBuilder.DropForeignKey(name: "FK_TeacherVerification_ReviewerUserId_UserAccount", schema: "profiles", table: "TeacherVerification");
            migrationBuilder.DropForeignKey(name: "FK_TeacherSubject_SubjectId_Subject", schema: "profiles", table: "TeacherSubject");
            migrationBuilder.DropForeignKey(name: "FK_IdentityCheck_UserId_UserAccount", schema: "profiles", table: "IdentityCheck");
            migrationBuilder.DropForeignKey(name: "FK_SafetyReport_ReporterUserId_UserAccount", schema: "safeguarding", table: "SafetyReport");
            migrationBuilder.DropForeignKey(name: "FK_SafetyReport_SubjectUserId_UserAccount", schema: "safeguarding", table: "SafetyReport");
            migrationBuilder.DropForeignKey(name: "FK_SafetyReport_AssignedToUserId_UserAccount", schema: "safeguarding", table: "SafetyReport");
            migrationBuilder.DropForeignKey(name: "FK_SafetyCaseEvent_ActorUserId_UserAccount", schema: "safeguarding", table: "SafetyCaseEvent");
            migrationBuilder.DropForeignKey(name: "FK_ClassOffering_TeacherId_TeacherProfile", schema: "classes", table: "ClassOffering");
            migrationBuilder.DropForeignKey(name: "FK_ClassOffering_SubjectId_Subject", schema: "classes", table: "ClassOffering");
            migrationBuilder.DropForeignKey(name: "FK_ClassOffering_SyllabusId_SyllabusVersion", schema: "classes", table: "ClassOffering");
            migrationBuilder.DropForeignKey(name: "FK_LiveSession_BatchId_ClassBatch", schema: "livesessions", table: "LiveSession");
            migrationBuilder.DropForeignKey(name: "FK_SeatHold_StudentId_StudentProfile", schema: "classes", table: "SeatHold");
            migrationBuilder.DropForeignKey(name: "FK_SeatHold_OrderId_OrderHeader", schema: "classes", table: "SeatHold");
            migrationBuilder.DropForeignKey(name: "FK_Enrollment_StudentId_StudentProfile", schema: "classes", table: "Enrollment");
            migrationBuilder.DropForeignKey(name: "FK_Enrollment_EntitlementId_Entitlement", schema: "classes", table: "Enrollment");
            migrationBuilder.DropForeignKey(name: "FK_Attendance_SessionId_LiveSession", schema: "classes", table: "Attendance");
            migrationBuilder.DropForeignKey(name: "FK_Attendance_StudentId_StudentProfile", schema: "classes", table: "Attendance");
            migrationBuilder.DropForeignKey(name: "FK_LearningResource_ClassId_ClassOffering", schema: "learningresources", table: "LearningResource");
            migrationBuilder.DropForeignKey(name: "FK_LearningResource_OwnerTeacherId_TeacherProfile", schema: "learningresources", table: "LearningResource");
            migrationBuilder.DropForeignKey(name: "FK_ResourceVersion_MediaAssetId_MediaAsset", schema: "learningresources", table: "ResourceVersion");
            migrationBuilder.DropForeignKey(name: "FK_OfferClassBatch_BatchId_ClassBatch", schema: "commerce", table: "OfferClassBatch");
            migrationBuilder.DropForeignKey(name: "FK_OrderHeader_StudentId_StudentProfile", schema: "commerce", table: "OrderHeader");
            migrationBuilder.DropForeignKey(name: "FK_Entitlement_StudentId_StudentProfile", schema: "commerce", table: "Entitlement");
            migrationBuilder.DropForeignKey(name: "FK_Refund_ApprovedByUserId_UserAccount", schema: "commerce", table: "Refund");
            migrationBuilder.DropForeignKey(name: "FK_TeacherEarning_EnrollmentId_Enrollment", schema: "payouts", table: "TeacherEarning");
            migrationBuilder.DropForeignKey(name: "FK_TeacherEarning_TeacherId_TeacherProfile", schema: "payouts", table: "TeacherEarning");
            migrationBuilder.DropForeignKey(name: "FK_PayoutBatch_ApprovedByUserId_UserAccount", schema: "payouts", table: "PayoutBatch");
            migrationBuilder.DropForeignKey(name: "FK_PaperSource_SubjectId_Subject", schema: "questionbank", table: "PaperSource");
            migrationBuilder.DropForeignKey(name: "FK_QuestionConcept_SyllabusId_SyllabusVersion", schema: "questionbank", table: "QuestionConcept");
            migrationBuilder.DropForeignKey(name: "FK_QuestionConcept_TopicId_Topic", schema: "questionbank", table: "QuestionConcept");
            migrationBuilder.DropForeignKey(name: "FK_QuestionMedia_MediaAssetId_MediaAsset", schema: "questionbank", table: "QuestionMedia");
            migrationBuilder.DropForeignKey(name: "FK_AnswerKeyVersion_ApprovedByUserId_UserAccount", schema: "questionbank", table: "AnswerKeyVersion");
            migrationBuilder.DropForeignKey(name: "FK_MediaAsset_OwnerUserId_UserAccount", schema: "media", table: "MediaAsset");
            migrationBuilder.DropForeignKey(name: "FK_ExplanationVideo_TranslationId_QuestionTranslation", schema: "media", table: "ExplanationVideo");
            migrationBuilder.DropForeignKey(name: "FK_ExplanationVideo_SubmittedByTeacherId_TeacherProfile", schema: "media", table: "ExplanationVideo");
            migrationBuilder.DropForeignKey(name: "FK_ContentReviewEvent_VideoId_ExplanationVideo", schema: "questionbank", table: "ContentReviewEvent");
            migrationBuilder.DropForeignKey(name: "FK_ContentReviewEvent_ReviewerUserId_UserAccount", schema: "questionbank", table: "ContentReviewEvent");
            migrationBuilder.DropForeignKey(name: "FK_MockPreset_SubjectId_Subject", schema: "assessment", table: "MockPreset");
            migrationBuilder.DropForeignKey(name: "FK_MockExam_StudentId_StudentProfile", schema: "assessment", table: "MockExam");
            migrationBuilder.DropForeignKey(name: "FK_MockExam_SubjectId_Subject", schema: "assessment", table: "MockExam");
            migrationBuilder.DropForeignKey(name: "FK_MockExam_PaperSourceId_PaperSource", schema: "assessment", table: "MockExam");
            migrationBuilder.DropForeignKey(name: "FK_MockExamTopic_TopicId_Topic", schema: "assessment", table: "MockExamTopic");
            migrationBuilder.DropForeignKey(name: "FK_MockExamItem_TranslationId_QuestionTranslation", schema: "assessment", table: "MockExamItem");
            migrationBuilder.DropForeignKey(name: "FK_MockExamItem_AnswerKeyId_AnswerKeyVersion", schema: "assessment", table: "MockExamItem");
            migrationBuilder.DropForeignKey(name: "FK_ExamAttempt_StudentId_StudentProfile", schema: "assessment", table: "ExamAttempt");
            migrationBuilder.DropForeignKey(name: "FK_AttemptAnswer_CanonicalOptionId_CanonicalOption", schema: "assessment", table: "AttemptAnswer");
            migrationBuilder.DropForeignKey(name: "FK_TeacherPaper_TeacherId_TeacherProfile", schema: "assessment", table: "TeacherPaper");
            migrationBuilder.DropForeignKey(name: "FK_TeacherPaper_SubjectId_Subject", schema: "assessment", table: "TeacherPaper");
            migrationBuilder.DropForeignKey(name: "FK_TeacherPaperItem_TranslationId_QuestionTranslation", schema: "assessment", table: "TeacherPaperItem");
            migrationBuilder.DropForeignKey(name: "FK_TeacherPaperItem_AnswerKeyId_AnswerKeyVersion", schema: "assessment", table: "TeacherPaperItem");
            migrationBuilder.DropForeignKey(name: "FK_Assignment_TeacherId_TeacherProfile", schema: "assessment", table: "Assignment");
            migrationBuilder.DropForeignKey(name: "FK_Assignment_BatchId_ClassBatch", schema: "assessment", table: "Assignment");
            migrationBuilder.DropForeignKey(name: "FK_AssignmentRecipient_StudentId_StudentProfile", schema: "assessment", table: "AssignmentRecipient");
            migrationBuilder.DropForeignKey(name: "FK_Notification_UserId_UserAccount", schema: "notifications", table: "Notification");
            migrationBuilder.DropForeignKey(name: "FK_AuditEvent_ActorUserId_UserAccount", schema: "auditreporting", table: "AuditEvent");
            migrationBuilder.DropForeignKey(name: "FK_ConsentRecord_VerifiedByUserId_UserAccount", schema: "safeguarding", table: "ConsentRecord");
            migrationBuilder.DropForeignKey(name: "FK_Attendance_CorrectedByUserId_UserAccount", schema: "classes", table: "Attendance");
            migrationBuilder.DropForeignKey(name: "FK_LearningResource_SubjectId_Subject", schema: "learningresources", table: "LearningResource");
            migrationBuilder.DropForeignKey(name: "FK_Refund_RequestedByUserId_UserAccount", schema: "commerce", table: "Refund");
            migrationBuilder.DropForeignKey(name: "FK_QuestionTranslation_ApprovedByUserId_UserAccount", schema: "questionbank", table: "QuestionTranslation");
            migrationBuilder.DropForeignKey(name: "FK_ExplanationText_ReviewedByUserId_UserAccount", schema: "questionbank", table: "ExplanationText");
            migrationBuilder.DropForeignKey(name: "FK_ExplanationVideo_ReviewedByUserId_UserAccount", schema: "media", table: "ExplanationVideo");
            migrationBuilder.DropForeignKey(name: "FK_TeacherPaperVersion_PublishedByUserId_UserAccount", schema: "assessment", table: "TeacherPaperVersion");
            migrationBuilder.DropForeignKey(name: "FK_StudentSubject_SubjectId_Subject", schema: "profiles", table: "StudentSubject");
            migrationBuilder.DropForeignKey(name: "FK_DemoVideo_MediaAssetId_MediaAsset", schema: "classes", table: "DemoVideo");
            migrationBuilder.DropForeignKey(name: "FK_DemoVideo_ReviewerUserId_UserAccount", schema: "classes", table: "DemoVideo");
        }
    }
}
