CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    migration_id character varying(150) NOT NULL,
    product_version character varying(32) NOT NULL,
    CONSTRAINT pk___ef_migrations_history PRIMARY KEY (migration_id)
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE EXTENSION IF NOT EXISTS citext;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE local_queue (
        id uuid NOT NULL,
        data jsonb NOT NULL,
        command_type character varying(250) NOT NULL,
        created_at_utc timestamp with time zone NOT NULL,
        locked_till_utc timestamp with time zone,
        try_count integer NOT NULL DEFAULT 0,
        CONSTRAINT pk_local_queue PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE users (
        id uuid NOT NULL,
        vk_id bigint,
        telegram_id bigint,
        telegram_linked_at_utc timestamp with time zone,
        vk_linked_at_utc timestamp with time zone,
        password_hash text,
        security_stamp text,
        created_at_utc timestamp with time zone NOT NULL,
        tokens_valid_after_utc timestamp with time zone,
        last_login_at_utc timestamp with time zone,
        CONSTRAINT pk_users PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE workspaces (
        id uuid NOT NULL,
        name character varying(100) NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_workspaces PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE account_admin_actions (
        id uuid NOT NULL,
        kind integer NOT NULL,
        admin_user_id uuid,
        target_user_id uuid NOT NULL,
        target_user_name character varying(20) NOT NULL,
        reason character varying(500) NOT NULL,
        created_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_account_admin_actions PRIMARY KEY (id),
        CONSTRAINT fk_account_admin_actions_users_admin_user_id FOREIGN KEY (admin_user_id) REFERENCES users (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE account_merges (
        id uuid NOT NULL,
        kept_user_id uuid,
        kept_user_name character varying(20) NOT NULL,
        removed_user_id uuid NOT NULL,
        removed_user_name character varying(20) NOT NULL,
        platform character varying(16) NOT NULL,
        created_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_account_merges PRIMARY KEY (id),
        CONSTRAINT fk_account_merges_users_kept_user_id FOREIGN KEY (kept_user_id) REFERENCES users (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE account_tokens (
        id uuid NOT NULL,
        user_id uuid NOT NULL,
        kind integer NOT NULL,
        hash character varying(64),
        email character varying(255),
        created_at_utc timestamp with time zone NOT NULL,
        expires_at_utc timestamp with time zone NOT NULL,
        used_at_utc timestamp with time zone,
        revoked_at_utc timestamp with time zone,
        mail_sent_at_utc timestamp with time zone,
        issued_by_user_id uuid,
        CONSTRAINT pk_account_tokens PRIMARY KEY (id),
        CONSTRAINT fk_account_tokens_users_issued_by_user_id FOREIGN KEY (issued_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
        CONSTRAINT fk_account_tokens_users_user_id FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE admin_access_log (
        id uuid NOT NULL,
        admin_user_id uuid,
        run_id uuid NOT NULL,
        workspace_id uuid NOT NULL,
        created_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_admin_access_log PRIMARY KEY (id),
        CONSTRAINT fk_admin_access_log_users_admin_user_id FOREIGN KEY (admin_user_id) REFERENCES users (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE admin_invitations (
        id uuid NOT NULL,
        token_hash bytea NOT NULL,
        roles integer NOT NULL,
        status integer NOT NULL,
        expires_utc timestamp with time zone NOT NULL,
        created_by_user_id uuid,
        accepted_by_user_id uuid,
        revoked_by_user_id uuid,
        created_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_admin_invitations PRIMARY KEY (id),
        CONSTRAINT fk_admin_invitations_users_accepted_by_user_id FOREIGN KEY (accepted_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
        CONSTRAINT fk_admin_invitations_users_created_by_user_id FOREIGN KEY (created_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
        CONSTRAINT fk_admin_invitations_users_revoked_by_user_id FOREIGN KEY (revoked_by_user_id) REFERENCES users (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE ai_models (
        id uuid NOT NULL,
        provider character varying(64) NOT NULL,
        key character varying(256) NOT NULL,
        display_name character varying(128) NOT NULL,
        priority integer NOT NULL,
        is_enabled boolean NOT NULL,
        is_local boolean NOT NULL,
        cost_in numeric(18,6) NOT NULL,
        cost_cached numeric(18,6) NOT NULL,
        cost_out numeric(18,6) NOT NULL,
        failure_count integer NOT NULL,
        open_until_utc timestamp with time zone,
        open_for_seconds integer NOT NULL,
        updated_utc timestamp with time zone NOT NULL,
        updated_by_user_id uuid,
        CONSTRAINT pk_ai_models PRIMARY KEY (id),
        CONSTRAINT fk_ai_models_users_updated_by_user_id FOREIGN KEY (updated_by_user_id) REFERENCES users (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE provider_ledger (
        id uuid NOT NULL,
        provider character varying(64) NOT NULL,
        kind integer NOT NULL,
        amount numeric(18,6) NOT NULL,
        period_from timestamp with time zone,
        period_to timestamp with time zone,
        comment character varying(500),
        created_utc timestamp with time zone NOT NULL,
        actor_user_id uuid,
        CONSTRAINT pk_provider_ledger PRIMARY KEY (id),
        CONSTRAINT fk_provider_ledger_users_actor_user_id FOREIGN KEY (actor_user_id) REFERENCES users (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE user_in_admin_roles (
        user_id uuid NOT NULL,
        role integer NOT NULL,
        granted_utc timestamp with time zone NOT NULL,
        granted_by_user_id uuid,
        CONSTRAINT pk_user_in_admin_roles PRIMARY KEY (user_id, role),
        CONSTRAINT fk_user_in_admin_roles_users_granted_by_user_id FOREIGN KEY (granted_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
        CONSTRAINT fk_user_in_admin_roles_users_user_id FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE assistant_facts (
        id uuid NOT NULL,
        workspace_id uuid NOT NULL,
        user_id uuid,
        kind integer NOT NULL,
        key character varying(64) NOT NULL,
        text character varying(200) NOT NULL,
        source_run_id uuid,
        created_at_utc timestamp with time zone NOT NULL,
        last_used_at_utc timestamp with time zone,
        use_count integer NOT NULL,
        CONSTRAINT pk_assistant_facts PRIMARY KEY (id),
        CONSTRAINT fk_assistant_facts_users_user_id FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
        CONSTRAINT fk_assistant_facts_workspaces_workspace_id FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE assistant_plans (
        id uuid NOT NULL,
        user_id uuid NOT NULL,
        workspace_id uuid NOT NULL,
        run_id uuid,
        status integer NOT NULL,
        operations jsonb NOT NULL,
        result jsonb,
        created_at_utc timestamp with time zone NOT NULL,
        applied_at_utc timestamp with time zone,
        CONSTRAINT pk_assistant_plans PRIMARY KEY (id),
        CONSTRAINT fk_assistant_plans_users_user_id FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
        CONSTRAINT fk_assistant_plans_workspaces_workspace_id FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE profiles (
        id uuid NOT NULL,
        user_name citext NOT NULL,
        user_name_is_generated boolean NOT NULL,
        avatar_id integer,
        email citext,
        email_confirmed boolean NOT NULL,
        phone_number character varying(255),
        language character varying(5) NOT NULL,
        comment text,
        is_adult boolean NOT NULL,
        has_accepted_terms boolean NOT NULL,
        primary_workspace_id uuid,
        CONSTRAINT pk_profiles PRIMARY KEY (id),
        CONSTRAINT fk_profiles_users_id FOREIGN KEY (id) REFERENCES users (id) ON DELETE CASCADE,
        CONSTRAINT fk_profiles_workspaces_primary_workspace_id FOREIGN KEY (primary_workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE user_in_permissions (
        workspace_id uuid NOT NULL,
        user_id uuid NOT NULL,
        permission_id integer NOT NULL,
        CONSTRAINT pk_user_in_permissions PRIMARY KEY (workspace_id, user_id, permission_id),
        CONSTRAINT fk_user_in_permissions_users_user_id FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
        CONSTRAINT fk_user_in_permissions_workspaces_workspace_id FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE workspace_assistant_limits (
        workspace_id uuid NOT NULL,
        tokens_per_day bigint,
        tokens_per_month bigint,
        cost_per_day numeric(18,6),
        cost_per_month numeric(18,6),
        updated_utc timestamp with time zone NOT NULL,
        updated_by_user_id uuid,
        CONSTRAINT pk_workspace_assistant_limits PRIMARY KEY (workspace_id),
        CONSTRAINT fk_workspace_assistant_limits_users_updated_by_user_id FOREIGN KEY (updated_by_user_id) REFERENCES users (id) ON DELETE SET NULL,
        CONSTRAINT fk_workspace_assistant_limits_workspaces_workspace_id FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE admin_jobs (
        id uuid NOT NULL,
        kind integer NOT NULL,
        model_id uuid NOT NULL,
        started_by_user_id uuid,
        created_utc timestamp with time zone NOT NULL,
        finished_utc timestamp with time zone,
        status integer NOT NULL,
        planned integer NOT NULL,
        done integer NOT NULL,
        skipped integer NOT NULL,
        failed integer NOT NULL,
        tokens_in bigint NOT NULL,
        tokens_cached bigint NOT NULL,
        tokens_out bigint NOT NULL,
        cost numeric(18,6) NOT NULL,
        report jsonb,
        error character varying(500),
        CONSTRAINT pk_admin_jobs PRIMARY KEY (id),
        CONSTRAINT fk_admin_jobs_ai_models_model_id FOREIGN KEY (model_id) REFERENCES ai_models (id) ON DELETE RESTRICT,
        CONSTRAINT fk_admin_jobs_users_started_by_user_id FOREIGN KEY (started_by_user_id) REFERENCES users (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE assistant_runs (
        id uuid NOT NULL,
        user_id uuid NOT NULL,
        workspace_id uuid NOT NULL,
        time_zone character varying(64) NOT NULL,
        language character varying(8) NOT NULL,
        status integer NOT NULL,
        step integer NOT NULL,
        escalated boolean NOT NULL,
        stop_reason integer,
        tokens_in bigint NOT NULL,
        tokens_cached bigint NOT NULL,
        tokens_out bigint NOT NULL,
        started_at_utc timestamp with time zone NOT NULL,
        finished_at_utc timestamp with time zone,
        current_activity character varying(64),
        attempts integer NOT NULL,
        ai_model_id uuid,
        CONSTRAINT pk_assistant_runs PRIMARY KEY (id),
        CONSTRAINT fk_assistant_runs_ai_models_ai_model_id FOREIGN KEY (ai_model_id) REFERENCES ai_models (id) ON DELETE RESTRICT,
        CONSTRAINT fk_assistant_runs_users_user_id FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
        CONSTRAINT fk_assistant_runs_workspaces_workspace_id FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE dialog_evaluations (
        id uuid NOT NULL,
        run_id uuid NOT NULL,
        model_id uuid NOT NULL,
        succeeded boolean,
        satisfaction integer,
        clarifications integer,
        replans integer,
        agent_mistake boolean,
        stop_reason integer,
        notes character varying(500),
        cost numeric(18,6) NOT NULL,
        created_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_dialog_evaluations PRIMARY KEY (id),
        CONSTRAINT fk_dialog_evaluations_ai_models_model_id FOREIGN KEY (model_id) REFERENCES ai_models (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE run_spend (
        id uuid NOT NULL,
        run_id uuid NOT NULL,
        workspace_id uuid NOT NULL,
        user_id uuid NOT NULL,
        model_id uuid NOT NULL,
        tokens_in bigint NOT NULL,
        tokens_cached bigint NOT NULL,
        tokens_out bigint NOT NULL,
        cost numeric(18,6) NOT NULL,
        created_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_run_spend PRIMARY KEY (id),
        CONSTRAINT fk_run_spend_ai_models_model_id FOREIGN KEY (model_id) REFERENCES ai_models (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE service_spend (
        id uuid NOT NULL,
        kind integer NOT NULL,
        model_id uuid,
        provider character varying(64) NOT NULL,
        model_key character varying(256) NOT NULL,
        tokens_in bigint NOT NULL,
        tokens_cached bigint NOT NULL,
        tokens_out bigint NOT NULL,
        seconds integer NOT NULL,
        cost numeric(18,6) NOT NULL,
        created_utc timestamp with time zone NOT NULL,
        workspace_id uuid,
        user_id uuid,
        CONSTRAINT pk_service_spend PRIMARY KEY (id),
        CONSTRAINT fk_service_spend_ai_models_model_id FOREIGN KEY (model_id) REFERENCES ai_models (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE workspace_invitations (
        id uuid NOT NULL,
        workspace_id uuid NOT NULL,
        created_by uuid,
        token uuid NOT NULL,
        invitee_name character varying(50),
        created_at_utc timestamp with time zone NOT NULL,
        expires_at_utc timestamp with time zone NOT NULL,
        accepted_at_utc timestamp with time zone,
        accepted_by uuid,
        revoked_at_utc timestamp with time zone,
        CONSTRAINT pk_workspace_invitations PRIMARY KEY (id),
        CONSTRAINT fk_workspace_invitations_profiles_accepted_by FOREIGN KEY (accepted_by) REFERENCES profiles (id) ON DELETE SET NULL,
        CONSTRAINT fk_workspace_invitations_profiles_created_by FOREIGN KEY (created_by) REFERENCES profiles (id) ON DELETE SET NULL,
        CONSTRAINT fk_workspace_invitations_workspaces_workspace_id FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE assistant_messages (
        id uuid NOT NULL,
        user_id uuid NOT NULL,
        workspace_id uuid NOT NULL,
        role integer NOT NULL,
        content text NOT NULL,
        run_id uuid,
        plan_id uuid,
        options jsonb,
        fact_ids jsonb,
        created_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_assistant_messages PRIMARY KEY (id),
        CONSTRAINT fk_assistant_messages_assistant_plans_plan_id FOREIGN KEY (plan_id) REFERENCES assistant_plans (id) ON DELETE SET NULL,
        CONSTRAINT fk_assistant_messages_assistant_runs_run_id FOREIGN KEY (run_id) REFERENCES assistant_runs (id) ON DELETE SET NULL,
        CONSTRAINT fk_assistant_messages_users_user_id FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
        CONSTRAINT fk_assistant_messages_workspaces_workspace_id FOREIGN KEY (workspace_id) REFERENCES workspaces (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE assistant_trace_steps (
        id bigint GENERATED BY DEFAULT AS IDENTITY,
        run_id uuid NOT NULL,
        step integer NOT NULL,
        kind character varying(16) NOT NULL,
        tool_name character varying(64),
        input text NOT NULL,
        output text,
        duration_ms integer NOT NULL,
        tokens_in integer NOT NULL,
        tokens_out integer NOT NULL,
        error text,
        created_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT pk_assistant_trace_steps PRIMARY KEY (id),
        CONSTRAINT fk_assistant_trace_steps_assistant_runs_run_id FOREIGN KEY (run_id) REFERENCES assistant_runs (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE TABLE workspace_invitation_permissions (
        invitation_id uuid NOT NULL,
        permission_id integer NOT NULL,
        CONSTRAINT pk_workspace_invitation_permissions PRIMARY KEY (invitation_id, permission_id),
        CONSTRAINT fk_workspace_invitation_permissions_workspace_invitations_invi FOREIGN KEY (invitation_id) REFERENCES workspace_invitations (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_account_admin_actions_admin_user_id ON account_admin_actions (admin_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_account_admin_actions_created_utc ON account_admin_actions (created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_account_admin_actions_target_user_id ON account_admin_actions (target_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_account_merges_kept_user_id ON account_merges (kept_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_account_merges_removed_user_id ON account_merges (removed_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_account_tokens_hash ON account_tokens (hash);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_account_tokens_issued_by_user_id ON account_tokens (issued_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_account_tokens_user_id_kind ON account_tokens (user_id, kind);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_access_log_admin_user_id_created_utc ON admin_access_log (admin_user_id, created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_access_log_created_utc ON admin_access_log (created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_invitations_accepted_by_user_id ON admin_invitations (accepted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_invitations_created_by_user_id ON admin_invitations (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_invitations_created_utc ON admin_invitations (created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_invitations_revoked_by_user_id ON admin_invitations (revoked_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_admin_invitations_token_hash ON admin_invitations (token_hash);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_jobs_kind_created_utc ON admin_jobs (kind, created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_jobs_model_id ON admin_jobs (model_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_admin_jobs_running ON admin_jobs (kind) WHERE status = 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_admin_jobs_started_by_user_id ON admin_jobs (started_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_ai_models_priority ON ai_models (priority);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_ai_models_updated_by_user_id ON ai_models (updated_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_facts_user_id ON assistant_facts (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_assistant_facts_workspace_id_user_id_kind_key ON assistant_facts (workspace_id, user_id, kind, key) NULLS NOT DISTINCT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_messages_plan_id ON assistant_messages (plan_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_messages_run_id ON assistant_messages (run_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_messages_user_id_workspace_id_id ON assistant_messages (user_id, workspace_id, id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_messages_workspace_id ON assistant_messages (workspace_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_plans_user_id_workspace_id_status ON assistant_plans (user_id, workspace_id, status);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_plans_workspace_id ON assistant_plans (workspace_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_runs_ai_model_id ON assistant_runs (ai_model_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_assistant_runs_running ON assistant_runs (user_id, workspace_id) WHERE status = 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_runs_user_id_workspace_id_status ON assistant_runs (user_id, workspace_id, status);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_runs_workspace_id ON assistant_runs (workspace_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_trace_steps_created_at_utc ON assistant_trace_steps (created_at_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_assistant_trace_steps_run_id_step ON assistant_trace_steps (run_id, step);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_dialog_evaluations_created_utc ON dialog_evaluations (created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_dialog_evaluations_model_id ON dialog_evaluations (model_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_dialog_evaluations_run_id ON dialog_evaluations (run_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_local_queue_command_type_created_at_utc ON local_queue (command_type, created_at_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_profiles_email ON profiles (email);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_profiles_primary_workspace_id ON profiles (primary_workspace_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_profiles_user_name ON profiles (user_name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_provider_ledger_actor_user_id ON provider_ledger (actor_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_provider_ledger_provider_kind ON provider_ledger (provider, kind);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_run_spend_created_utc ON run_spend (created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_run_spend_model_id ON run_spend (model_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_run_spend_run_id ON run_spend (run_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_run_spend_workspace_id_created_utc ON run_spend (workspace_id, created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_service_spend_created_utc ON service_spend (created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_service_spend_model_id ON service_spend (model_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_service_spend_workspace_id_created_utc ON service_spend (workspace_id, created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_user_in_admin_roles_granted_by_user_id ON user_in_admin_roles (granted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_user_in_permissions_user_id ON user_in_permissions (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_users_telegram_id ON users (telegram_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_users_vk_id ON users (vk_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_workspace_assistant_limits_updated_by_user_id ON workspace_assistant_limits (updated_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_workspace_invitations_accepted_by ON workspace_invitations (accepted_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_workspace_invitations_created_at_utc ON workspace_invitations (created_at_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_workspace_invitations_created_by ON workspace_invitations (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE UNIQUE INDEX ix_workspace_invitations_token ON workspace_invitations (token);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    CREATE INDEX ix_workspace_invitations_workspace_id ON workspace_invitations (workspace_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102121159_Init') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261102121159_Init', '10.0.14');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102171902_AssistantLiveRunAndSpendCaps') THEN
    DROP INDEX ix_assistant_runs_running;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102171902_AssistantLiveRunAndSpendCaps') THEN
    ALTER TABLE assistant_runs ADD cleared boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102171902_AssistantLiveRunAndSpendCaps') THEN
    CREATE INDEX ix_service_spend_user_id_created_utc ON service_spend (user_id, created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102171902_AssistantLiveRunAndSpendCaps') THEN
    CREATE INDEX ix_run_spend_user_id_created_utc ON run_spend (user_id, created_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102171902_AssistantLiveRunAndSpendCaps') THEN

                    UPDATE assistant_runs SET finished_at_utc = now()
                    WHERE id IN (
                        SELECT id FROM (
                            SELECT id, row_number() OVER (
                                PARTITION BY user_id, workspace_id ORDER BY started_at_utc DESC, id DESC) AS rn
                            FROM assistant_runs
                            WHERE finished_at_utc IS NULL) live
                        WHERE live.rn > 1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102171902_AssistantLiveRunAndSpendCaps') THEN
    CREATE UNIQUE INDEX ix_assistant_runs_running ON assistant_runs (user_id, workspace_id) WHERE finished_at_utc IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261102171902_AssistantLiveRunAndSpendCaps') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261102171902_AssistantLiveRunAndSpendCaps', '10.0.14');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261103083241_TechDebtBackend') THEN
    CREATE TABLE data_protection_keys (
        id integer GENERATED BY DEFAULT AS IDENTITY,
        friendly_name text,
        xml text,
        CONSTRAINT pk_data_protection_keys PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261103083241_TechDebtBackend') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261103083241_TechDebtBackend', '10.0.14');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261205170628_RemoveVkLogin') THEN
    DROP INDEX ix_users_vk_id;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261205170628_RemoveVkLogin') THEN
    ALTER TABLE users DROP COLUMN vk_id;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261205170628_RemoveVkLogin') THEN
    ALTER TABLE users DROP COLUMN vk_linked_at_utc;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261205170628_RemoveVkLogin') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261205170628_RemoveVkLogin', '10.0.14');
    END IF;
END $EF$;
COMMIT;

