using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Modules.ServiceDesk.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameLocationToBranch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalStageApproverRule_ResolverType",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalStageApproverRule_Value",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule");

            migrationBuilder.RenameColumn(
                name: "LocationId",
                schema: "ServiceDesk",
                table: "ServiceRequest",
                newName: "BranchId");

            migrationBuilder.RenameColumn(
                name: "LocationId",
                schema: "ServiceDesk",
                table: "ApprovalWorkflowDefinition",
                newName: "BranchId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalStageApproverRule_ResolverType",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule",
                sql: "([ResolverType] IN ( N'User', N'Role', N'Capability', N'EmployeeManager', N'RequesterManager', N'BranchAdmin', N'CustomEmail' ))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalStageApproverRule_Value",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule",
                sql: "( ([ResolverType] = N'User' AND [ResolverUserId] IS NOT NULL) OR ([ResolverType] = N'Role' AND [ResolverRoleId] IS NOT NULL) OR ([ResolverType] = N'Capability' AND [ResolverCapabilityName] IS NOT NULL) OR ([ResolverType] = N'EmployeeManager') OR ([ResolverType] = N'RequesterManager') OR ([ResolverType] = N'BranchAdmin' AND [ResolverCapabilityName] IS NOT NULL) OR ([ResolverType] = N'CustomEmail' AND [ResolverEmail] IS NOT NULL) )");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalStageApproverRule_ResolverType",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalStageApproverRule_Value",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule");

            migrationBuilder.RenameColumn(
                name: "BranchId",
                schema: "ServiceDesk",
                table: "ServiceRequest",
                newName: "LocationId");

            migrationBuilder.RenameColumn(
                name: "BranchId",
                schema: "ServiceDesk",
                table: "ApprovalWorkflowDefinition",
                newName: "LocationId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalStageApproverRule_ResolverType",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule",
                sql: "([ResolverType] IN ( N'User', N'Role', N'Capability', N'EmployeeManager', N'RequesterManager', N'LocationBranchAdmin', N'CustomEmail' ))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalStageApproverRule_Value",
                schema: "ServiceDesk",
                table: "ApprovalStageApproverRule",
                sql: "( ([ResolverType] = N'User' AND [ResolverUserId] IS NOT NULL) OR ([ResolverType] = N'Role' AND [ResolverRoleId] IS NOT NULL) OR ([ResolverType] = N'Capability' AND [ResolverCapabilityName] IS NOT NULL) OR ([ResolverType] = N'EmployeeManager') OR ([ResolverType] = N'RequesterManager') OR ([ResolverType] = N'LocationBranchAdmin' AND [ResolverCapabilityName] IS NOT NULL) OR ([ResolverType] = N'CustomEmail' AND [ResolverEmail] IS NOT NULL) )");
        }
    }
}
