using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M006_RetainHistoryAndFixForumReportRelationships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId1",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId1",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropIndex(
                name: "IX_ForumReports_ForumCommentId1",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropIndex(
                name: "IX_ForumReports_ForumPostId1",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropColumn(
                name: "ForumCommentId1",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropColumn(
                name: "ForumPostId1",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports",
                column: "ForumCommentId",
                principalSchema: "community",
                principalTable: "ForumComments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports",
                column: "ForumPostId",
                principalSchema: "community",
                principalTable: "ForumPosts",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.AddColumn<Guid>(
                name: "ForumCommentId1",
                schema: "community",
                table: "ForumReports",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ForumPostId1",
                schema: "community",
                table: "ForumReports",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ForumReports_ForumCommentId1",
                schema: "community",
                table: "ForumReports",
                column: "ForumCommentId1");

            migrationBuilder.CreateIndex(
                name: "IX_ForumReports_ForumPostId1",
                schema: "community",
                table: "ForumReports",
                column: "ForumPostId1");

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports",
                column: "ForumCommentId",
                principalSchema: "community",
                principalTable: "ForumComments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId1",
                schema: "community",
                table: "ForumReports",
                column: "ForumCommentId1",
                principalSchema: "community",
                principalTable: "ForumComments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports",
                column: "ForumPostId",
                principalSchema: "community",
                principalTable: "ForumPosts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId1",
                schema: "community",
                table: "ForumReports",
                column: "ForumPostId1",
                principalSchema: "community",
                principalTable: "ForumPosts",
                principalColumn: "Id");
        }
    }
}
