
-- ============================================================
-- CHARLIE SHOP
-- SPRINT 4
-- IDENTIFICADOR COMERCIAL DE VENTAS
-- Archivo: identificador_comercial_ventas.sql
-- ============================================================

BEGIN;

-- ============================================================
-- 1. AGREGAR IDENTIFICADOR COMERCIAL A LA TABLA VENTA
-- ============================================================

ALTER TABLE public.venta
ADD COLUMN codigo_venta VARCHAR(20)
GENERATED ALWAYS AS (
    'VEN' || LPAD(
        id_venta::TEXT,
        GREATEST(6, LENGTH(id_venta::TEXT)),
        '0'
    )
) STORED;


-- ============================================================
-- 2. GARANTIZAR QUE EL CODIGO SEA UNICO
-- ============================================================

ALTER TABLE public.venta
ADD CONSTRAINT uq_venta_codigo_venta
UNIQUE (codigo_venta);


-- ============================================================
-- 3. VERIFICAR LOS IDENTIFICADORES GENERADOS
-- ============================================================

SELECT
    id_venta,
    codigo_venta,
    fecha,
    cliente_id,
    total_neto,
    estado,
    usuario_id
FROM public.venta
ORDER BY id_venta;


COMMIT;

-- ============================================================
-- FIN DEL SCRIPT
-- ============================================================
