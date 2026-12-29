using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lumos.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ActionApprovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CapabilityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TargetDeviceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ArgumentsHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ResourceIdentifier = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    OperationName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DecidedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConsumedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsConsumed = table.Column<bool>(type: "bit", nullable: false),
                    ConsumedByExecutionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequesterSessionIdHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    RequestCorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ActionApprovals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Conversations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MessageCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Conversations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OwnerProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PreferredLanguage = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "en"),
                    ResponseStyle = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "conversational"),
                    PreferredAvatar = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PreferredVoice = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    TimeZoneId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ExplicitPreferences = table.Column<string>(type: "nvarchar(max)", maxLength: 4096, nullable: true),
                    MemoryEnabled = table.Column<bool>(type: "bit", nullable: false),
                    ConversationRetentionDays = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OwnerProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Reminders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    FireAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RecurrenceRule = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    NextFireAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    LastDeliveredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeliveryCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reminders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScheduledTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CapabilityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TargetDeviceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ArgumentsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 4096, nullable: false),
                    NextFireAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RecurrenceRule = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TimeZoneId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RequiresApproval = table.Column<bool>(type: "bit", nullable: false),
                    MaxRetries = table.Column<int>(type: "int", nullable: false),
                    MissedRunPolicy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    ClaimedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SuspendedForReviewSince = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduledTasks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WorkflowDefinitions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    DefaultTargetDeviceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StepsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 32000, nullable: false),
                    MaxDurationSeconds = table.Column<int>(type: "int", nullable: false),
                    StopOnFailure = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ConversationMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", maxLength: 32000, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsVisible = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConversationMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConversationMessages_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MemoryRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", maxLength: 8192, nullable: false),
                    SourceType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SourceConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ConfidenceScore = table.Column<float>(type: "real", nullable: false),
                    IsOwnerConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    RetentionPolicy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemoryRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemoryRecords_Conversations_SourceConversationId",
                        column: x => x.SourceConversationId,
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "WorkflowExecutions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    LastCompletedStepIndex = table.Column<int>(type: "int", nullable: false),
                    InitiatorType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CancellationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ElapsedMs = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowExecutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkflowExecutions_WorkflowDefinitions_WorkflowDefinitionId",
                        column: x => x.WorkflowDefinitionId,
                        principalTable: "WorkflowDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MemoryAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemoryRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ActorType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Timestamp = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemoryAuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemoryAuditLogs_MemoryRecords_MemoryRecordId",
                        column: x => x.MemoryRecordId,
                        principalTable: "MemoryRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MemoryEmbeddings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemoryRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModelName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Dimensions = table.Column<int>(type: "int", nullable: false),
                    VectorBlob = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemoryEmbeddings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemoryEmbeddings_MemoryRecords_MemoryRecordId",
                        column: x => x.MemoryRecordId,
                        principalTable: "MemoryRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CapabilityExecutions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CapabilityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TargetDeviceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ArgumentsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 4096, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ResultPayload = table.Column<string>(type: "nvarchar(max)", maxLength: 65536, nullable: true),
                    ErrorCode = table.Column<int>(type: "int", nullable: false),
                    ApprovalTokenHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    InitiatorType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WorkflowExecutionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ScheduledTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ElapsedMs = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CapabilityExecutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CapabilityExecutions_ScheduledTasks_ScheduledTaskId",
                        column: x => x.ScheduledTaskId,
                        principalTable: "ScheduledTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CapabilityExecutions_WorkflowExecutions_WorkflowExecutionId",
                        column: x => x.WorkflowExecutionId,
                        principalTable: "WorkflowExecutions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "WorkflowStepExecutions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowExecutionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StepIndex = table.Column<int>(type: "int", nullable: false),
                    CapabilityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ResultPayload = table.Column<string>(type: "nvarchar(max)", maxLength: 65536, nullable: true),
                    ErrorCode = table.Column<int>(type: "int", nullable: false),
                    WasSkipped = table.Column<bool>(type: "bit", nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ElapsedMs = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowStepExecutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkflowStepExecutions_WorkflowExecutions_WorkflowExecutionId",
                        column: x => x.WorkflowExecutionId,
                        principalTable: "WorkflowExecutions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExecutionAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CapabilityExecutionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Event = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ActorType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CapabilityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TargetDeviceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SafeDetail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Timestamp = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecutionAuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExecutionAuditLogs_CapabilityExecutions_CapabilityExecutionId",
                        column: x => x.CapabilityExecutionId,
                        principalTable: "CapabilityExecutions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ActionApprovals_ExpiresAtUtc",
                table: "ActionApprovals",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ActionApprovals_IsConsumed",
                table: "ActionApprovals",
                column: "IsConsumed");

            migrationBuilder.CreateIndex(
                name: "IX_ActionApprovals_RequesterSessionIdHash",
                table: "ActionApprovals",
                column: "RequesterSessionIdHash");

            migrationBuilder.CreateIndex(
                name: "IX_ActionApprovals_Status",
                table: "ActionApprovals",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ActionApprovals_TokenHash",
                table: "ActionApprovals",
                column: "TokenHash",
                unique: true,
                filter: "[TokenHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityExecutions_CapabilityId",
                table: "CapabilityExecutions",
                column: "CapabilityId");

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityExecutions_RequestedAtUtc",
                table: "CapabilityExecutions",
                column: "RequestedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityExecutions_ScheduledTaskId",
                table: "CapabilityExecutions",
                column: "ScheduledTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityExecutions_Status",
                table: "CapabilityExecutions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityExecutions_TargetDeviceId",
                table: "CapabilityExecutions",
                column: "TargetDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityExecutions_WorkflowExecutionId",
                table: "CapabilityExecutions",
                column: "WorkflowExecutionId");

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_ConversationId_CreatedAtUtc",
                table: "ConversationMessages",
                columns: new[] { "ConversationId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionAuditLogs_CapabilityExecutionId",
                table: "ExecutionAuditLogs",
                column: "CapabilityExecutionId");

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionAuditLogs_Timestamp",
                table: "ExecutionAuditLogs",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryAuditLogs_MemoryRecordId",
                table: "MemoryAuditLogs",
                column: "MemoryRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryAuditLogs_Timestamp",
                table: "MemoryAuditLogs",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryEmbeddings_MemoryRecordId",
                table: "MemoryEmbeddings",
                column: "MemoryRecordId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MemoryRecords_Category",
                table: "MemoryRecords",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryRecords_IsDeleted",
                table: "MemoryRecords",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryRecords_IsOwnerConfirmed",
                table: "MemoryRecords",
                column: "IsOwnerConfirmed");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryRecords_SourceConversationId",
                table: "MemoryRecords",
                column: "SourceConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_Reminders_FireAtUtc",
                table: "Reminders",
                column: "FireAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Reminders_IsActive",
                table: "Reminders",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_Reminders_IsDeleted",
                table: "Reminders",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledTasks_ClaimedAtUtc",
                table: "ScheduledTasks",
                column: "ClaimedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledTasks_IsActive",
                table: "ScheduledTasks",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledTasks_IsDeleted",
                table: "ScheduledTasks",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledTasks_NextFireAtUtc",
                table: "ScheduledTasks",
                column: "NextFireAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledTasks_SuspendedForReviewSince",
                table: "ScheduledTasks",
                column: "SuspendedForReviewSince");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowDefinitions_IsActive",
                table: "WorkflowDefinitions",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowDefinitions_IsDeleted",
                table: "WorkflowDefinitions",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowExecutions_StartedAtUtc",
                table: "WorkflowExecutions",
                column: "StartedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowExecutions_Status",
                table: "WorkflowExecutions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowExecutions_WorkflowDefinitionId",
                table: "WorkflowExecutions",
                column: "WorkflowDefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowStepExecutions_WorkflowExecutionId_StepIndex",
                table: "WorkflowStepExecutions",
                columns: new[] { "WorkflowExecutionId", "StepIndex" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ActionApprovals");

            migrationBuilder.DropTable(
                name: "ConversationMessages");

            migrationBuilder.DropTable(
                name: "ExecutionAuditLogs");

            migrationBuilder.DropTable(
                name: "MemoryAuditLogs");

            migrationBuilder.DropTable(
                name: "MemoryEmbeddings");

            migrationBuilder.DropTable(
                name: "OwnerProfiles");

            migrationBuilder.DropTable(
                name: "Reminders");

            migrationBuilder.DropTable(
                name: "WorkflowStepExecutions");

            migrationBuilder.DropTable(
                name: "CapabilityExecutions");

            migrationBuilder.DropTable(
                name: "MemoryRecords");

            migrationBuilder.DropTable(
                name: "ScheduledTasks");

            migrationBuilder.DropTable(
                name: "WorkflowExecutions");

            migrationBuilder.DropTable(
                name: "Conversations");

            migrationBuilder.DropTable(
                name: "WorkflowDefinitions");
        }
    }
}
