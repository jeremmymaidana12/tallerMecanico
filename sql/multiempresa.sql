-- Multiempresa: cada registro pertenece a una empresa y cada empresa tiene sus modulos habilitados.
--
-- La aplicacion lo ejecuta sola al conectarse (Db.AsegurarEsquema), asi que no hace falta
-- importarlo a mano. Este archivo es el mismo script, por si se quiere correr desde phpMyAdmin.
-- Se puede ejecutar mas de una vez. Hacer un respaldo de la base antes de la primera vez.
--
-- Los registros existentes sin empresa quedan en la primera empresa (la de menor id).
-- Marcas y modelos siguen siendo un catalogo comun a todas las empresas.
-- Las tablas de detalle (factura_detalle, ventas_detalle, pagos y los detalles de las ordenes)
-- no llevan id_empresa: la heredan de su cabecera.

SET NAMES utf8mb4;

-- 0. Si la base no tiene ninguna empresa se crea una, para poder asignarle los registros.
INSERT INTO empresas (nombre)
SELECT 'Mi Taller' FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM empresas);

INSERT INTO sucursales (id_empresa, nombre, punto_expedicion)
SELECT e.id, 'Casa Central', '001-001'
  FROM empresas e
 WHERE NOT EXISTS (SELECT 1 FROM sucursales s WHERE s.id_empresa = e.id);

-- 1. Empresas activas/inactivas y administrador del sistema.
ALTER TABLE empresas  ADD COLUMN IF NOT EXISTS activa TINYINT(1) NOT NULL DEFAULT 1;
ALTER TABLE empleados ADD COLUMN IF NOT EXISTS es_admin_sistema TINYINT(1) NOT NULL DEFAULT 0;

UPDATE empleados SET es_admin_sistema = 1 WHERE correo IN ('admin@taller.com', 'sistema@taller.com');

-- 2. Clientes: ya tenian id_empresa, pero podia quedar vacio.
UPDATE clientes c
  JOIN sucursales s ON s.id = c.id_sucursal
   SET c.id_empresa = s.id_empresa
 WHERE c.id_empresa IS NULL;

UPDATE clientes SET id_empresa = (SELECT MIN(id) FROM empresas) WHERE id_empresa IS NULL;

ALTER TABLE clientes MODIFY COLUMN id_empresa INT(11) NOT NULL;

-- 3. Vehiculos: la empresa sale de su cliente.
ALTER TABLE vehiculos ADD COLUMN IF NOT EXISTS id_empresa INT(11) NULL DEFAULT NULL;

UPDATE vehiculos v
  JOIN clientes c ON c.id = v.id_cliente
   SET v.id_empresa = c.id_empresa
 WHERE v.id_empresa IS NULL;

UPDATE vehiculos SET id_empresa = (SELECT MIN(id) FROM empresas) WHERE id_empresa IS NULL;

ALTER TABLE vehiculos
    MODIFY COLUMN id_empresa INT(11) NOT NULL,
    ADD INDEX IF NOT EXISTS idx_vehiculos_empresa (id_empresa),
    ADD CONSTRAINT fk_vehiculos_empresa FOREIGN KEY IF NOT EXISTS (id_empresa) REFERENCES empresas (id);

-- 4. Articulos, categorias y servicios: los existentes quedan en la primera empresa.
ALTER TABLE articulos ADD COLUMN IF NOT EXISTS id_empresa INT(11) NULL DEFAULT NULL;
UPDATE articulos SET id_empresa = (SELECT MIN(id) FROM empresas) WHERE id_empresa IS NULL;
ALTER TABLE articulos
    MODIFY COLUMN id_empresa INT(11) NOT NULL,
    ADD INDEX IF NOT EXISTS idx_articulos_empresa (id_empresa),
    ADD CONSTRAINT fk_articulos_empresa FOREIGN KEY IF NOT EXISTS (id_empresa) REFERENCES empresas (id);

ALTER TABLE categorias ADD COLUMN IF NOT EXISTS id_empresa INT(11) NULL DEFAULT NULL;
UPDATE categorias SET id_empresa = (SELECT MIN(id) FROM empresas) WHERE id_empresa IS NULL;
ALTER TABLE categorias
    MODIFY COLUMN id_empresa INT(11) NOT NULL,
    ADD INDEX IF NOT EXISTS idx_categorias_empresa (id_empresa),
    ADD CONSTRAINT fk_categorias_empresa FOREIGN KEY IF NOT EXISTS (id_empresa) REFERENCES empresas (id);

ALTER TABLE servicios ADD COLUMN IF NOT EXISTS id_empresa INT(11) NULL DEFAULT NULL;
UPDATE servicios SET id_empresa = (SELECT MIN(id) FROM empresas) WHERE id_empresa IS NULL;
ALTER TABLE servicios
    MODIFY COLUMN id_empresa INT(11) NOT NULL,
    ADD INDEX IF NOT EXISTS idx_servicios_empresa (id_empresa),
    ADD CONSTRAINT fk_servicios_empresa FOREIGN KEY IF NOT EXISTS (id_empresa) REFERENCES empresas (id);

-- 5. Modulos que se pueden habilitar por empresa.
CREATE TABLE IF NOT EXISTS modulos (
    id      INT(11)      NOT NULL AUTO_INCREMENT,
    codigo  VARCHAR(30)  NOT NULL,
    nombre  VARCHAR(100) NOT NULL,
    orden   INT(11)      NOT NULL DEFAULT 0,
    PRIMARY KEY (id),
    UNIQUE KEY uq_modulos_codigo (codigo)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

INSERT INTO modulos (codigo, nombre, orden) VALUES
    ('ordenes',    'Órdenes de trabajo', 1),
    ('vehiculos',  'Vehículos', 2),
    ('clientes',   'Clientes', 3),
    ('catalogos',  'Catálogos (marcas, modelos y categorías)', 4),
    ('articulos',  'Artículos', 5),
    ('ventas',     'Ventas', 6),
    ('facturas',   'Facturas', 7)
ON DUPLICATE KEY UPDATE nombre = VALUES(nombre), orden = VALUES(orden);

CREATE TABLE IF NOT EXISTS empresa_modulos (
    id_empresa  INT(11)    NOT NULL,
    id_modulo   INT(11)    NOT NULL,
    habilitado  TINYINT(1) NOT NULL DEFAULT 1,
    PRIMARY KEY (id_empresa, id_modulo),
    KEY idx_em_modulo (id_modulo),
    CONSTRAINT fk_em_empresa FOREIGN KEY (id_empresa) REFERENCES empresas (id) ON DELETE CASCADE,
    CONSTRAINT fk_em_modulo  FOREIGN KEY (id_modulo)  REFERENCES modulos (id)  ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Las empresas que ya existen arrancan con todos los modulos habilitados.
-- Lo que ya se configuro no se toca (INSERT IGNORE).
INSERT IGNORE INTO empresa_modulos (id_empresa, id_modulo, habilitado)
SELECT e.id, m.id, 1 FROM empresas e CROSS JOIN modulos m;

-- 6. Facturas: la empresa sale de su sucursal. Va al final: la aplicacion usa este
--    ultimo paso para saber si el script ya se aplico completo.
ALTER TABLE facturas ADD COLUMN IF NOT EXISTS id_empresa INT(11) NULL DEFAULT NULL;

UPDATE facturas f
  JOIN sucursales s ON s.id = f.id_sucursal
   SET f.id_empresa = s.id_empresa
 WHERE f.id_empresa IS NULL;

ALTER TABLE facturas
    MODIFY COLUMN id_empresa INT(11) NOT NULL,
    ADD INDEX IF NOT EXISTS idx_facturas_empresa (id_empresa),
    ADD CONSTRAINT fk_facturas_empresa FOREIGN KEY IF NOT EXISTS (id_empresa) REFERENCES empresas (id);
