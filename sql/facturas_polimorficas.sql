-- Facturas polimorficas: una factura puede venir de una orden de trabajo o de una venta.
--
-- facturas.id_orden se reemplaza por el par (tabla, id_tabla):
--   tabla    = 'ordenes_trabajo' o 'ventas_cabecera'  (de donde sale la factura)
--   id_tabla = id del registro en esa tabla
-- En C# lo maneja la clase Facturar (Servicios/Facturar.cs) con una subclase por origen.
--
-- La aplicacion lo ejecuta sola al conectarse (Db.AsegurarEsquema), despues de multiempresa.sql.
-- Este archivo es el mismo script, por si se quiere correr desde phpMyAdmin (despues de multiempresa.sql).
-- Se puede ejecutar mas de una vez. Hacer un respaldo de la base antes de la primera vez.

SET NAMES utf8mb4;

-- 1. Columnas nuevas (todavia aceptan NULL para poder completarlas).
ALTER TABLE facturas
    ADD COLUMN IF NOT EXISTS tabla ENUM('ordenes_trabajo','ventas_cabecera') NULL DEFAULT NULL AFTER id,
    ADD COLUMN IF NOT EXISTS id_tabla BIGINT UNSIGNED NULL DEFAULT NULL AFTER tabla,
    ADD COLUMN IF NOT EXISTS id_cliente INT(11) NULL DEFAULT NULL AFTER id_tabla,
    ADD COLUMN IF NOT EXISTS total DECIMAL(15,2) NOT NULL DEFAULT 0 AFTER nro_factura,
    ADD COLUMN IF NOT EXISTS iva DECIMAL(15,2) NOT NULL DEFAULT 0 AFTER total;

-- 2. Las facturas existentes salen todas de ordenes de trabajo (id_orden).
--    Si id_orden ya no existe (el script ya corrio), no se hace nada.
SET @hay_id_orden = (SELECT COUNT(*) FROM information_schema.columns
                      WHERE table_schema = DATABASE() AND table_name = 'facturas' AND column_name = 'id_orden');
SET @sql = IF(@hay_id_orden > 0,
    'UPDATE facturas SET tabla = ''ordenes_trabajo'', id_tabla = id_orden WHERE tabla IS NULL',
    'DO 0');
PREPARE paso FROM @sql;
EXECUTE paso;
DEALLOCATE PREPARE paso;

-- 3. Cliente de cada factura (de la orden: vehiculo -> cliente; de la venta: directo).
UPDATE facturas f
  JOIN ordenes_trabajo o ON o.id = f.id_tabla
  JOIN vehiculos v       ON v.id = o.id_vehiculo
   SET f.id_cliente = v.id_cliente
 WHERE f.tabla = 'ordenes_trabajo' AND f.id_cliente IS NULL;

UPDATE facturas f
  JOIN ventas_cabecera vc ON vc.id = f.id_tabla
   SET f.id_cliente = vc.id_cliente
 WHERE f.tabla = 'ventas_cabecera' AND f.id_cliente IS NULL;

-- 4. Totales a partir del detalle. "gravada" ya incluye el IVA 10% (IVA = gravada / 11).
UPDATE facturas f
  JOIN (SELECT id_factura,
               SUM(gravada + exenta)       AS total,
               ROUND(SUM(gravada) / 11, 2) AS iva
          FROM factura_detalle
      GROUP BY id_factura) d ON d.id_factura = f.id
   SET f.total = d.total, f.iva = d.iva
 WHERE f.total = 0;

-- 5. Se quita id_orden (su clave foranea y su indice) y el origen pasa a ser obligatorio.
ALTER TABLE facturas DROP FOREIGN KEY IF EXISTS facturas_ibfk_1;
ALTER TABLE facturas DROP INDEX IF EXISTS id_orden;
ALTER TABLE facturas DROP COLUMN IF EXISTS id_orden;

ALTER TABLE facturas
    MODIFY COLUMN tabla ENUM('ordenes_trabajo','ventas_cabecera') NOT NULL,
    MODIFY COLUMN id_tabla BIGINT UNSIGNED NOT NULL,
    ADD INDEX IF NOT EXISTS idx_facturas_origen (tabla, id_tabla),
    ADD INDEX IF NOT EXISTS idx_facturas_cliente (id_cliente),
    ADD CONSTRAINT fk_facturas_cliente FOREIGN KEY IF NOT EXISTS (id_cliente) REFERENCES clientes (id);

-- 6. Las ventas permiten cantidades con decimales (ej.: 1,5 litros de aceite).
ALTER TABLE factura_detalle MODIFY COLUMN cantidad DECIMAL(12,3) NOT NULL DEFAULT 1;
