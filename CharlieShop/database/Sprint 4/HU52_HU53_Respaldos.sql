-- Configuración de respaldos
CREATE TABLE IF NOT EXISTS configuracion_respaldo (
    id SMALLINT PRIMARY KEY DEFAULT 1 CHECK (id = 1),
    habilitado BOOLEAN NOT NULL DEFAULT FALSE,
    frecuencia VARCHAR(10) NOT NULL DEFAULT 'DIARIA',
    hora_programada TIME NOT NULL DEFAULT '02:00',
    dia_semana SMALLINT NOT NULL DEFAULT 1,
    ultima_ejecucion TIMESTAMP NULL,
    fecha_actualizacion TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    usuario_actualizacion INTEGER NULL,

    CONSTRAINT chk_config_frecuencia
        CHECK (frecuencia IN ('DIARIA', 'SEMANAL')),

    CONSTRAINT chk_config_dia
        CHECK (dia_semana BETWEEN 0 AND 6),

    CONSTRAINT fk_config_usuario
        FOREIGN KEY (usuario_actualizacion)
        REFERENCES usuario(id_usuario)
);

INSERT INTO configuracion_respaldo (id)
VALUES (1)
ON CONFLICT (id) DO NOTHING;


-- Historial de restauraciones
CREATE TABLE IF NOT EXISTS historial_restauracion (
    id_historial_restauracion INTEGER
        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,

    respaldo_id INTEGER NULL,
    ruta_archivo VARCHAR(500) NOT NULL,
    fecha_hora TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    estado VARCHAR(20) NOT NULL,
    observaciones TEXT,
    usuario_id INTEGER NULL,

    CONSTRAINT chk_historial_estado
        CHECK (estado IN ('EXITOSA', 'FALLIDA')),

    CONSTRAINT fk_historial_respaldo
        FOREIGN KEY (respaldo_id)
        REFERENCES respaldo(id_respaldo)
        ON DELETE SET NULL,

    CONSTRAINT fk_historial_usuario
        FOREIGN KEY (usuario_id)
        REFERENCES usuario(id_usuario)
);

------------------------------------------

BEGIN;

ALTER TABLE public.respaldo
ADD CONSTRAINT fk_respaldo_usuario
FOREIGN KEY (usuario_id)
REFERENCES public.usuario (id_usuario)
ON UPDATE NO ACTION
ON DELETE NO ACTION;

ALTER TABLE public.configuracion_respaldo
ADD CONSTRAINT fk_config_usuario
FOREIGN KEY (usuario_actualizacion)
REFERENCES public.usuario (id_usuario)
ON UPDATE NO ACTION
ON DELETE NO ACTION;

ALTER TABLE public.historial_restauracion
ADD CONSTRAINT fk_historial_usuario
FOREIGN KEY (usuario_id)
REFERENCES public.usuario (id_usuario)
ON UPDATE NO ACTION
ON DELETE NO ACTION;

COMMIT;