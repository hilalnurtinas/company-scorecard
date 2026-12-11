using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <summary>
    /// Spec 0019 — Giderler: kategoriler, giderler, aylık tekrar kuralları ve atlanan aylar; olay kaydına
    /// <c>previous_date</c> ve <c>category_id</c> (ALTER, satır güncellenmez; plan R4 — açıklama sütunu yok).
    /// Var olan her kuruma dört varsayılan kategori eklenir; yeni kuruma <c>organizations</c> AFTER INSERT
    /// tetikleyicisi ekler (plan R3; ham SQL yalnız migration'da). Down, gider ya da gider olayı varken açık
    /// mesajla, hiçbir şeyi değiştirmeden düşer (0012 F-4 deseni).
    /// </summary>
    public partial class AddExpenses : Migration
    {
        /// <summary>Gider ya da gider olayı varken geri alma veriyi kaybettirir.</summary>
        public const string DownGuardMessage =
            "AddExpenses geri alınamaz: gider, tekrar kuralı ya da gider olayı var (spec 0019).";

        /// <summary>Varsayılan kategoriler (<see cref="Domain.Expenses.ExpenseCategory.Defaults"/> ile aynı sıra).</summary>
        private const string DefaultCategoriesSql =
            "('Personel', 'PERSONEL', 1), ('Taşeron / dış hizmet', 'TAŞERON / DIŞ HİZMET', 2), "
            + "('Ofis ve operasyon', 'OFİS VE OPERASYON', 3), ('Pazarlama', 'PAZARLAMA', 4)";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "category_id",
                table: "event_log",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "previous_date",
                table: "event_log",
                type: "date",
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "expense_categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(
                        type: "character varying(60)",
                        maxLength: 60,
                        nullable: false
                    ),
                    normalized_name = table.Column<string>(
                        type: "character varying(120)",
                        maxLength: 120,
                        nullable: false
                    ),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expense_categories", x => x.id);
                    table.ForeignKey(
                        name: "fk_expense_categories_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "expense_recurrences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: false
                    ),
                    description = table.Column<string>(
                        type: "character varying(200)",
                        maxLength: 200,
                        nullable: true
                    ),
                    day_of_month = table.Column<int>(type: "integer", nullable: false),
                    start_period = table.Column<DateOnly>(type: "date", nullable: false),
                    end_period = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expense_recurrences", x => x.id);
                    table.CheckConstraint(
                        "ck_expense_recurrences_amount_positive_cents",
                        "amount > 0 AND amount = round(amount, 2)"
                    );
                    table.CheckConstraint(
                        "ck_expense_recurrences_day_of_month",
                        "day_of_month BETWEEN 1 AND 31"
                    );
                    table.CheckConstraint(
                        "ck_expense_recurrences_end_after_start",
                        "end_period IS NULL OR end_period >= start_period"
                    );
                    table.ForeignKey(
                        name: "fk_expense_recurrences_expense_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "expense_categories",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_expense_recurrences_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "expense_recurrence_skips",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recurrence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<DateOnly>(type: "date", nullable: false),
                    skipped_by = table.Column<Guid>(type: "uuid", nullable: false),
                    skipped_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expense_recurrence_skips", x => x.id);
                    table.ForeignKey(
                        name: "fk_expense_recurrence_skips_expense_recurrences_recurrence_id",
                        column: x => x.recurrence_id,
                        principalTable: "expense_recurrences",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_expense_recurrence_skips_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "expenses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    period = table.Column<DateOnly>(type: "date", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: false
                    ),
                    description = table.Column<string>(
                        type: "character varying(200)",
                        maxLength: 200,
                        nullable: true
                    ),
                    recurrence_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expenses", x => x.id);
                    table.CheckConstraint(
                        "ck_expenses_amount_positive_cents",
                        "amount > 0 AND amount = round(amount, 2)"
                    );
                    table.ForeignKey(
                        name: "fk_expenses_expense_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "expense_categories",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_expenses_expense_recurrences_recurrence_id",
                        column: x => x.recurrence_id,
                        principalTable: "expense_recurrences",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_expenses_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ux_expense_categories_organization_id_normalized_name",
                table: "expense_categories",
                columns: new[] { "organization_id", "normalized_name" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_expense_recurrence_skips_organization_id",
                table: "expense_recurrence_skips",
                column: "organization_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_expense_recurrence_skips_recurrence_id_period",
                table: "expense_recurrence_skips",
                columns: new[] { "recurrence_id", "period" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_expense_recurrences_category_id",
                table: "expense_recurrences",
                column: "category_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_expense_recurrences_organization_id",
                table: "expense_recurrences",
                column: "organization_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_expenses_category_id",
                table: "expenses",
                column: "category_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_expenses_organization_id_period_date",
                table: "expenses",
                columns: new[] { "organization_id", "period", "date" }
            );

            migrationBuilder.CreateIndex(
                name: "ux_expenses_recurrence_id_period",
                table: "expenses",
                columns: new[] { "recurrence_id", "period" },
                unique: true,
                filter: "recurrence_id IS NOT NULL"
            );

            // Var olan kurumlara ve (tetikleyiciyle) her yeni kuruma dört varsayılan kategori (plan R3).
            migrationBuilder.Sql(
                $"""
                INSERT INTO expense_categories (id, organization_id, name, normalized_name, created_at)
                SELECT gen_random_uuid(), o.id, d.name, d.normalized_name, now() + d.ord * interval '1 microsecond'
                FROM organizations o
                CROSS JOIN (VALUES {DefaultCategoriesSql}) AS d(name, normalized_name, ord);

                CREATE FUNCTION organizations_add_default_expense_categories() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO expense_categories (id, organization_id, name, normalized_name, created_at)
                    SELECT gen_random_uuid(), NEW.id, d.name, d.normalized_name, now() + d.ord * interval '1 microsecond'
                    FROM (VALUES {DefaultCategoriesSql}) AS d(name, normalized_name, ord);
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER trg_organizations_add_default_expense_categories
                    AFTER INSERT ON organizations
                    FOR EACH ROW EXECUTE FUNCTION organizations_add_default_expense_categories();
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM expenses) OR EXISTS (SELECT 1 FROM expense_recurrences)
                        OR EXISTS (SELECT 1 FROM event_log WHERE entity_type IN ('expense', 'expense_recurrence')) THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;

                DROP TRIGGER trg_organizations_add_default_expense_categories ON organizations;
                DROP FUNCTION organizations_add_default_expense_categories();
                """
            );

            migrationBuilder.DropTable(name: "expense_recurrence_skips");

            migrationBuilder.DropTable(name: "expenses");

            migrationBuilder.DropTable(name: "expense_recurrences");

            migrationBuilder.DropTable(name: "expense_categories");

            migrationBuilder.DropColumn(name: "category_id", table: "event_log");

            migrationBuilder.DropColumn(name: "previous_date", table: "event_log");
        }
    }
}
