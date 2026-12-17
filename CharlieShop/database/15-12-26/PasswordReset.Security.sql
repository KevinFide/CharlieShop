-- Charlie Shop: almacenamiento de tokens de recuperación
-- Ejecutar una sola vez en la base de datos charlie_shop.

CREATE TABLE IF NOT EXISTS password_reset_token (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    usuario_id INTEGER NOT NULL REFERENCES usuario(id_usuario) ON DELETE CASCADE,
    token_hash CHAR(64) NOT NULL UNIQUE,
    expires_at TIMESTAMP WITH TIME ZONE NOT NULL,
    created_at TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
    used_at TIMESTAMP WITH TIME ZONE NULL
);

CREATE INDEX IF NOT EXISTS ix_password_reset_token_usuario
    ON password_reset_token(usuario_id);

CREATE INDEX IF NOT EXISTS ix_password_reset_token_expira
    ON password_reset_token(expires_at)
    WHERE used_at IS NULL;

-- Limpieza opcional periódica de tokens antiguos:
-- DELETE FROM password_reset_token
-- WHERE expires_at < CURRENT_TIMESTAMP - INTERVAL '30 days';
