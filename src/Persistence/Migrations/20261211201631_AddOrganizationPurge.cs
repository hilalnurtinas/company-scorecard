using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <summary>
    /// Spec 0018 (ADR-0007): kurum silme kapısı. Kurum yalnız <c>purge_organization(org, istek anahtarı)</c>
    /// yoluyla silinir: fonksiyon işlem içinde <c>scorecard.purge_org</c> ayarını açar, kurumu siler (FK
    /// CASCADE), kurumun dışında kalan salt ekleme <c>organization_purges</c> kaydını yazar ve kapıyı kapatır.
    /// Dört salt ekleme tablosunun tetikleyicileri DELETE'e yalnız bu ayar satırın kurumuna eşitken izin verir;
    /// UPDATE ve TRUNCATE her zaman reddedilir. Kapı bir niyet işaretidir, güvenlik sınırı değildir: uygulama
    /// rolü ayarı kendisi de yazabilir (ADR-0007, Consequences). Model değişmez; ham SQL yalnız migration'da.
    /// </summary>
    public partial class AddOrganizationPurge : Migration
    {
        /// <summary>Silme kaydı varken geri alma kaydı kaybettirir; Down açık mesajla, hiçbir şeyi değiştirmeden düşer.</summary>
        public const string DownGuardMessage =
            "AddOrganizationPurge geri alınamaz: silme kaydı var (ADR-0007).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TABLE organization_purges (
                    id uuid NOT NULL DEFAULT gen_random_uuid(),
                    organization_id uuid NOT NULL,
                    purged_at timestamp with time zone NOT NULL DEFAULT now(),
                    request_key text NOT NULL,
                    CONSTRAINT pk_organization_purges PRIMARY KEY (id),
                    CONSTRAINT ck_organization_purges_request_key
                        CHECK (request_key ~ '^[A-Za-z0-9._-]{1,64}$')
                );

                CREATE FUNCTION organization_purges_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'organization_purges is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE TRIGGER trg_organization_purges_reject_update_delete
                    BEFORE UPDATE OR DELETE ON organization_purges
                    FOR EACH ROW EXECUTE FUNCTION organization_purges_reject_change();

                CREATE TRIGGER trg_organization_purges_reject_truncate
                    BEFORE TRUNCATE ON organization_purges
                    FOR EACH STATEMENT EXECUTE FUNCTION organization_purges_reject_change();
                """
            );

            // Kapı: DELETE yalnız silme yolunun bu satırın kurumu için açtığı ayarla geçer (TRUNCATE'te OLD yok,
            // her zaman reddedilir). Gövdeler önceki migration'larla aynı, yalnız kapı satırı eklenir.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION event_log_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE'
                        AND OLD.organization_id::text = current_setting('scorecard.purge_org', true) THEN
                        RETURN OLD;
                    END IF;
                    RAISE EXCEPTION 'event_log is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE OR REPLACE FUNCTION quote_revisions_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD.sent_date IS NULL THEN
                            RETURN NEW;
                        END IF;
                    END IF;
                    IF TG_OP = 'DELETE'
                        AND OLD.organization_id::text = current_setting('scorecard.purge_org', true) THEN
                        RETURN OLD;
                    END IF;
                    RAISE EXCEPTION 'quote_revisions is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001', TABLE = TG_TABLE_NAME;
                END;
                $$;

                CREATE OR REPLACE FUNCTION collection_reversals_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE'
                        AND OLD.organization_id::text = current_setting('scorecard.purge_org', true) THEN
                        RETURN OLD;
                    END IF;
                    RAISE EXCEPTION 'collection_reversals is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE OR REPLACE FUNCTION target_changes_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE'
                        AND OLD.organization_id::text = current_setting('scorecard.purge_org', true) THEN
                        RETURN OLD;
                    END IF;
                    RAISE EXCEPTION 'target_changes is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                DROP TRIGGER trg_collection_reversals_reject_update ON collection_reversals;
                CREATE TRIGGER trg_collection_reversals_reject_update_delete
                    BEFORE UPDATE OR DELETE ON collection_reversals
                    FOR EACH ROW EXECUTE FUNCTION collection_reversals_reject_change();

                DROP TRIGGER trg_target_changes_reject_update ON target_changes;
                CREATE TRIGGER trg_target_changes_reject_update_delete
                    BEFORE UPDATE OR DELETE ON target_changes
                    FOR EACH ROW EXECUTE FUNCTION target_changes_reject_change();
                """
            );

            // Tek silme yolu: anahtar ve kurum denetlenir, kapı açılır, kurum silinir (CASCADE; silinmediyse hata),
            // kayıt yazılır, kapı kapanır. Hata olursa çağıranın işlemi geri alınır; kayıt da oluşmaz.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION purge_organization(p_organization_id uuid, p_request_key text) RETURNS void
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF p_request_key IS NULL OR p_request_key !~ '^[A-Za-z0-9._-]{1,64}$' THEN
                        RAISE EXCEPTION 'purge_organization: request key must be a ticket key ([A-Za-z0-9._-], 1-64)'
                            USING ERRCODE = 'P0001';
                    END IF;
                    IF NOT EXISTS (SELECT 1 FROM organizations WHERE id = p_organization_id) THEN
                        RAISE EXCEPTION 'purge_organization: organization % not found', p_organization_id
                            USING ERRCODE = 'P0001';
                    END IF;

                    PERFORM set_config('scorecard.purge_org', p_organization_id::text, true);
                    DELETE FROM organizations WHERE id = p_organization_id;
                    -- Varlık denetimi DELETE'in sonucuna bağlı: baştaki EXISTS kilitsizdir, eşzamanlı ikinci
                    -- çağrı birincinin işlemini bekleyip 0 satır siler (review round 1 M-1).
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'purge_organization: organization % not found', p_organization_id
                            USING ERRCODE = 'P0001';
                    END IF;
                    INSERT INTO organization_purges (organization_id, request_key)
                        VALUES (p_organization_id, p_request_key);
                    PERFORM set_config('scorecard.purge_org', '', true);
                END;
                $$;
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
                    IF EXISTS (SELECT 1 FROM organization_purges) THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            // 0007, 0008, 0013 ve 0015'teki kapısız hâl.
            migrationBuilder.Sql(
                """
                DROP FUNCTION purge_organization(uuid, text);

                DROP TRIGGER trg_target_changes_reject_update_delete ON target_changes;
                CREATE TRIGGER trg_target_changes_reject_update
                    BEFORE UPDATE ON target_changes
                    FOR EACH ROW EXECUTE FUNCTION target_changes_reject_change();

                DROP TRIGGER trg_collection_reversals_reject_update_delete ON collection_reversals;
                CREATE TRIGGER trg_collection_reversals_reject_update
                    BEFORE UPDATE ON collection_reversals
                    FOR EACH ROW EXECUTE FUNCTION collection_reversals_reject_change();

                CREATE OR REPLACE FUNCTION event_log_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'event_log is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE OR REPLACE FUNCTION quote_revisions_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD.sent_date IS NULL THEN
                            RETURN NEW;
                        END IF;
                    END IF;
                    RAISE EXCEPTION 'quote_revisions is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001', TABLE = TG_TABLE_NAME;
                END;
                $$;

                CREATE OR REPLACE FUNCTION collection_reversals_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'collection_reversals is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE OR REPLACE FUNCTION target_changes_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'target_changes is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                DROP TABLE organization_purges;
                DROP FUNCTION organization_purges_reject_change();
                """
            );
        }
    }
}
