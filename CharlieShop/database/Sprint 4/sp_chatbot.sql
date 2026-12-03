CREATE TABLE conversacion (
    id_conversacion SERIAL PRIMARY KEY,
    usuario_id INTEGER NOT NULL,
    titulo VARCHAR(150) NOT NULL DEFAULT 'Nueva conversación',
    fecha_creacion TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    fecha_actualizacion TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    activa BOOLEAN NOT NULL DEFAULT TRUE,

    CONSTRAINT fk_conversacion_usuario
        FOREIGN KEY (usuario_id)
        REFERENCES usuario(id_usuario)
);

CREATE TABLE mensaje (
    id_mensaje SERIAL PRIMARY KEY,
    conversacion_id INTEGER NOT NULL,
    rol VARCHAR(20) NOT NULL,
    contenido TEXT NOT NULL,
    fecha_creacion TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    estado_lectura BOOLEAN NOT NULL DEFAULT FALSE,
    fecha_lectura TIMESTAMP NULL,
    estado_procesamiento VARCHAR(20) NOT NULL DEFAULT 'completado',

    CONSTRAINT fk_mensaje_conversacion
        FOREIGN KEY (conversacion_id)
        REFERENCES conversacion(id_conversacion),

    CONSTRAINT chk_mensaje_rol
        CHECK (rol IN ('user', 'assistant')),

    CONSTRAINT chk_mensaje_procesamiento
        CHECK (estado_procesamiento IN (
            'pendiente',
            'procesando',
            'completado',
            'fallido'
        ))
);

CREATE INDEX idx_conversacion_usuario
    ON conversacion(usuario_id);

CREATE INDEX idx_mensaje_conversacion_fecha
    ON mensaje(conversacion_id, fecha_creacion);

CREATE INDEX idx_mensaje_no_leido
    ON mensaje(conversacion_id, estado_lectura)
    WHERE rol = 'assistant' AND estado_lectura = FALSE;

BEGIN;

-- Identificar la conversación principal de cada usuario
WITH conversaciones_principales AS (
    SELECT
        usuario_id,
        MIN(id_conversacion) AS id_principal
    FROM conversacion
    GROUP BY usuario_id
)

-- Mover todos los mensajes a la conversación principal
UPDATE mensaje m
SET conversacion_id = cp.id_principal
FROM conversacion c
INNER JOIN conversaciones_principales cp
    ON cp.usuario_id = c.usuario_id
WHERE m.conversacion_id = c.id_conversacion
  AND c.id_conversacion <> cp.id_principal;

-- Actualizar fecha de la conversación principal
UPDATE conversacion c
SET fecha_actualizacion = (
    SELECT MAX(m.fecha_creacion)
    FROM mensaje m
    WHERE m.conversacion_id = c.id_conversacion
)
WHERE c.id_conversacion = (
    SELECT MIN(c2.id_conversacion)
    FROM conversacion c2
    WHERE c2.usuario_id = c.usuario_id
);

-- Eliminar conversaciones duplicadas
DELETE FROM conversacion c
WHERE c.id_conversacion <> (
    SELECT MIN(c2.id_conversacion)
    FROM conversacion c2
    WHERE c2.usuario_id = c.usuario_id
);

-- Garantizar una sola conversación por usuario
ALTER TABLE conversacion
ADD CONSTRAINT uq_conversacion_usuario UNIQUE (usuario_id);

COMMIT;
