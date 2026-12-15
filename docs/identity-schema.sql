CREATE TABLE "users" (
  "id" uuid PRIMARY KEY,
  "phone" varchar(16) NOT NULL UNIQUE,
  "first_name" varchar(100),
  "last_name" varchar(100),
  "email" varchar(256),
  "is_blocked" boolean NOT NULL DEFAULT false,
  "created_at" timestamptz NOT NULL,
  "last_login_at" timestamptz
);

CREATE TABLE "user_roles" (
  "user_id" uuid NOT NULL,
  "role" varchar(32) NOT NULL,
  "created_at" timestamptz NOT NULL,
  PRIMARY KEY ("user_id", "role")
);

CREATE INDEX "ix_user_roles_role" ON "user_roles" ("role");

CREATE TABLE "refresh_tokens" (
  "id" uuid PRIMARY KEY,
  "user_id" uuid NOT NULL,
  "token_hash" varchar(128) NOT NULL UNIQUE,
  "device_id" varchar(128),
  "device_name" varchar(128),
  "created_at" timestamptz NOT NULL,
  "expires_at" timestamptz NOT NULL,
  "revoked_at" timestamptz,
  "replaced_by_token_id" uuid
);

CREATE TABLE "otp_codes" (
  "id" uuid PRIMARY KEY,
  "phone" varchar(16) NOT NULL,
  "code_hash" varchar(128) NOT NULL,
  "attempts" integer NOT NULL DEFAULT 0,
  "created_at" timestamptz NOT NULL,
  "expires_at" timestamptz NOT NULL,
  "consumed_at" timestamptz
);

CREATE INDEX "ix_otp_codes_phone_created_at" ON "otp_codes" ("phone", "created_at");

ALTER TABLE "user_roles" ADD FOREIGN KEY ("user_id") REFERENCES "users" ("id") ON DELETE CASCADE;

ALTER TABLE "refresh_tokens" ADD FOREIGN KEY ("user_id") REFERENCES "users" ("id");
