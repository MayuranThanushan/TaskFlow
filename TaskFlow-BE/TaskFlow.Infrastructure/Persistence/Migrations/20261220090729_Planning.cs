using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace TaskFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Planning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ActivityLogs_ActionType",
                table: "ActivityLogs");

            migrationBuilder.CreateTable(
                name: "ChecklistItems",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    Text = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false),
                    IsDone = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChecklistItems", x => x.Id);
                    table.CheckConstraint("CK_ChecklistItems_Text", "CHAR_LENGTH(TRIM(`Text`)) > 0");
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "Milestones",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    DueDate = table.Column<DateTime>(type: "date", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Milestones", x => x.Id);
                    table.UniqueConstraint("AK_Milestones_WorkspaceId_ProjectId_Id", x => new { x.WorkspaceId, x.ProjectId, x.Id });
                    table.CheckConstraint("CK_Milestones_Name", "CHAR_LENGTH(TRIM(`Name`)) > 0");
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "ProjectPlanSettings",
                columns: table => new
                {
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    WipLimit = table.Column<int>(type: "int", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectPlanSettings", x => x.ProjectId);
                    table.CheckConstraint("CK_ProjectPlanSettings_Wip", "`WipLimit` IS NULL OR `WipLimit` BETWEEN 1 AND 100");
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "RecurrenceRules",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    Frequency = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Interval = table.Column<int>(type: "int", nullable: false),
                    TimeZone = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    AnchorDate = table.Column<DateTime>(type: "date", nullable: false),
                    LocalTime = table.Column<TimeSpan>(type: "time(0)", nullable: false),
                    EndsOn = table.Column<DateTime>(type: "date", nullable: true),
                    NextOccurrence = table.Column<int>(type: "int", nullable: false),
                    NextDueUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PausedReason = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecurrenceRules", x => x.Id);
                    table.CheckConstraint("CK_RecurrenceRules_Interval", "`Interval` BETWEEN 1 AND 52");
                    table.ForeignKey(
                        name: "FK_RecurrenceRules_WorkspaceMemberships_WorkspaceId_CreatedByUs~",
                        columns: x => new { x.WorkspaceId, x.CreatedByUserId },
                        principalTable: "WorkspaceMemberships",
                        principalColumns: new[] { "WorkspaceId", "UserId" },
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "TaskLabels",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Color = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskLabels", x => x.Id);
                    table.UniqueConstraint("AK_TaskLabels_WorkspaceId_ProjectId_Id", x => new { x.WorkspaceId, x.ProjectId, x.Id });
                    table.CheckConstraint("CK_TaskLabels_Name", "CHAR_LENGTH(TRIM(`Name`)) > 0");
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "TaskLinks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    SourceTaskId = table.Column<long>(type: "bigint", nullable: false),
                    TargetTaskId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskLinks", x => x.Id);
                    table.CheckConstraint("CK_TaskLinks_Kind", "`Kind` IN ('Subtask','BlockedBy','Related')");
                    table.CheckConstraint("CK_TaskLinks_Self", "`SourceTaskId` <> `TargetTaskId`");
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "TaskMilestones",
                columns: table => new
                {
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    MilestoneId = table.Column<long>(type: "bigint", nullable: false),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskMilestones", x => x.TaskId);
                    table.ForeignKey(
                        name: "FK_TaskMilestones_Milestones_WorkspaceId_ProjectId_MilestoneId",
                        columns: x => new { x.WorkspaceId, x.ProjectId, x.MilestoneId },
                        principalTable: "Milestones",
                        principalColumns: new[] { "WorkspaceId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "RecurrenceInstances",
                columns: table => new
                {
                    RuleId = table.Column<long>(type: "bigint", nullable: false),
                    OccurrenceDate = table.Column<DateTime>(type: "date", nullable: false),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecurrenceInstances", x => new { x.RuleId, x.OccurrenceDate });
                    table.ForeignKey(
                        name: "FK_RecurrenceInstances_RecurrenceRules_RuleId",
                        column: x => x.RuleId,
                        principalTable: "RecurrenceRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "TaskLabelLinks",
                columns: table => new
                {
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    LabelId = table.Column<long>(type: "bigint", nullable: false),
                    WorkspaceId = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskLabelLinks", x => new { x.TaskId, x.LabelId });
                    table.ForeignKey(
                        name: "FK_TaskLabelLinks_TaskLabels_WorkspaceId_ProjectId_LabelId",
                        columns: x => new { x.WorkspaceId, x.ProjectId, x.LabelId },
                        principalTable: "TaskLabels",
                        principalColumns: new[] { "WorkspaceId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ActivityLogs_ActionType",
                table: "ActivityLogs",
                sql: "`ActionType` IN ('ProjectCreated','ProjectUpdated','ProjectDeleted','MemberAdded','MemberRemoved','TaskCreated','TaskUpdated','TaskAssigned','TaskUnassigned','TaskStatusChanged','TaskDeleted','MemberRoleChanged','ProjectOwnershipTransferred','TaskMoved','TaskRankRebalanced','TaskPlanChanged','ProjectPlanChanged','AttachmentAdded','AttachmentDeleted')");

            migrationBuilder.CreateIndex(
                name: "IX_ChecklistItems_WorkspaceId_ProjectId_TaskId_Id",
                table: "ChecklistItems",
                columns: new[] { "WorkspaceId", "ProjectId", "TaskId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Milestones_ProjectId_DueDate",
                table: "Milestones",
                columns: new[] { "ProjectId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectPlanSettings_WorkspaceId_ProjectId",
                table: "ProjectPlanSettings",
                columns: new[] { "WorkspaceId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_RecurrenceInstances_WorkspaceId_ProjectId_TaskId",
                table: "RecurrenceInstances",
                columns: new[] { "WorkspaceId", "ProjectId", "TaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_RecurrenceRules_NextDueUtc",
                table: "RecurrenceRules",
                column: "NextDueUtc");

            migrationBuilder.CreateIndex(
                name: "IX_RecurrenceRules_TaskId",
                table: "RecurrenceRules",
                column: "TaskId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurrenceRules_WorkspaceId_CreatedByUserId",
                table: "RecurrenceRules",
                columns: new[] { "WorkspaceId", "CreatedByUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_RecurrenceRules_WorkspaceId_ProjectId_TaskId",
                table: "RecurrenceRules",
                columns: new[] { "WorkspaceId", "ProjectId", "TaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskLabelLinks_WorkspaceId_ProjectId_LabelId",
                table: "TaskLabelLinks",
                columns: new[] { "WorkspaceId", "ProjectId", "LabelId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskLabelLinks_WorkspaceId_ProjectId_TaskId",
                table: "TaskLabelLinks",
                columns: new[] { "WorkspaceId", "ProjectId", "TaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskLabels_ProjectId_Name",
                table: "TaskLabels",
                columns: new[] { "ProjectId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskLinks_SourceTaskId_TargetTaskId_Kind",
                table: "TaskLinks",
                columns: new[] { "SourceTaskId", "TargetTaskId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskLinks_WorkspaceId_ProjectId_SourceTaskId",
                table: "TaskLinks",
                columns: new[] { "WorkspaceId", "ProjectId", "SourceTaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskLinks_WorkspaceId_ProjectId_TargetTaskId",
                table: "TaskLinks",
                columns: new[] { "WorkspaceId", "ProjectId", "TargetTaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskMilestones_WorkspaceId_ProjectId_MilestoneId",
                table: "TaskMilestones",
                columns: new[] { "WorkspaceId", "ProjectId", "MilestoneId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskMilestones_WorkspaceId_ProjectId_TaskId",
                table: "TaskMilestones",
                columns: new[] { "WorkspaceId", "ProjectId", "TaskId" });

            // The provider cannot model keys shared with the v1 schema; enforce company, project and task parents here.
            migrationBuilder.Sql("ALTER TABLE `TaskLabels` ADD CONSTRAINT `FK_TaskLabels_Projects_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`) REFERENCES `Projects` (`WorkspaceId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `Milestones` ADD CONSTRAINT `FK_Milestones_Projects_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`) REFERENCES `Projects` (`WorkspaceId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `ProjectPlanSettings` ADD CONSTRAINT `FK_ProjectPlanSettings_Projects_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`) REFERENCES `Projects` (`WorkspaceId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `TaskLabelLinks` ADD CONSTRAINT `FK_TaskLabelLinks_TaskId_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`,`TaskId`) REFERENCES `Tasks` (`WorkspaceId`,`ProjectId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `ChecklistItems` ADD CONSTRAINT `FK_ChecklistItems_TaskId_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`,`TaskId`) REFERENCES `Tasks` (`WorkspaceId`,`ProjectId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `TaskLinks` ADD CONSTRAINT `FK_TaskLinks_SourceTaskId_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`,`SourceTaskId`) REFERENCES `Tasks` (`WorkspaceId`,`ProjectId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `TaskLinks` ADD CONSTRAINT `FK_TaskLinks_TargetTaskId_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`,`TargetTaskId`) REFERENCES `Tasks` (`WorkspaceId`,`ProjectId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `TaskMilestones` ADD CONSTRAINT `FK_TaskMilestones_TaskId_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`,`TaskId`) REFERENCES `Tasks` (`WorkspaceId`,`ProjectId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `RecurrenceRules` ADD CONSTRAINT `FK_RecurrenceRules_TaskId_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`,`TaskId`) REFERENCES `Tasks` (`WorkspaceId`,`ProjectId`,`Id`) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE `RecurrenceInstances` ADD CONSTRAINT `FK_RecurrenceInstances_TaskId_Scope` FOREIGN KEY (`WorkspaceId`,`ProjectId`,`TaskId`) REFERENCES `Tasks` (`WorkspaceId`,`ProjectId`,`Id`) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChecklistItems");

            migrationBuilder.DropTable(
                name: "ProjectPlanSettings");

            migrationBuilder.DropTable(
                name: "RecurrenceInstances");

            migrationBuilder.DropTable(
                name: "TaskLabelLinks");

            migrationBuilder.DropTable(
                name: "TaskLinks");

            migrationBuilder.DropTable(
                name: "TaskMilestones");

            migrationBuilder.DropTable(
                name: "RecurrenceRules");

            migrationBuilder.DropTable(
                name: "TaskLabels");

            migrationBuilder.DropTable(
                name: "Milestones");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ActivityLogs_ActionType",
                table: "ActivityLogs");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ActivityLogs_ActionType",
                table: "ActivityLogs",
                sql: "`ActionType` IN ('ProjectCreated','ProjectUpdated','ProjectDeleted','MemberAdded','MemberRemoved','TaskCreated','TaskUpdated','TaskAssigned','TaskUnassigned','TaskStatusChanged','TaskDeleted','MemberRoleChanged','ProjectOwnershipTransferred','TaskMoved','TaskRankRebalanced')");
        }
    }
}
