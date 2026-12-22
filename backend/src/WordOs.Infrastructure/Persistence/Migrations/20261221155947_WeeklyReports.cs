using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WordOs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WeeklyReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "weekly_reports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    week_start = table.Column<DateOnly>(type: "date", nullable: false),
                    week_end = table.Column<DateOnly>(type: "date", nullable: false),
                    report_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    total_words_added = table.Column<int>(type: "integer", nullable: false),
                    total_words_activated = table.Column<int>(type: "integer", nullable: false),
                    learning_days = table.Column<int>(type: "integer", nullable: false),
                    learning_sessions = table.Column<int>(type: "integer", nullable: false),
                    learning_duration = table.Column<long>(type: "bigint", nullable: true),
                    daily_mission_completion_rate = table.Column<double>(type: "double precision", nullable: true),
                    weekly_review_accuracy = table.Column<double>(type: "double precision", nullable: true),
                    film_completion_status = table.Column<bool>(type: "boolean", nullable: true),
                    goal_met = table.Column<bool>(type: "boolean", nullable: false),
                    report_data_json = table.Column<string>(type: "jsonb", nullable: false),
                    generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    viewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    viewed_session_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weekly_reports", x => x.id);
                    table.ForeignKey(
                        name: "FK_weekly_reports_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_weekly_reports_user_id_week_start",
                table: "weekly_reports",
                columns: new[] { "user_id", "week_start" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_weekly_reports_week_end",
                table: "weekly_reports",
                column: "week_end");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "weekly_reports");
        }
    }
}
