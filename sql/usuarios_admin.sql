-- Usuarios administradores: uno por empresa y un administrador del sistema.
-- Se puede ejecutar mas de una vez (si el correo ya existe, se actualiza la clave y el rol).
-- Las claves NO estan en este archivo: solo su hash PBKDF2 (mismo formato que Seguridad.cs).
-- Empresas segun datos_prueba.sql: 1 = Taller El Piston, 2 = Auto Service Guarani, 3 = Mecanica Rapida del Este.

SET NAMES utf8mb4;

-- Marca de administrador del sistema (el unico que podra dar de alta empresas y habilitar modulos).
ALTER TABLE empleados
    ADD COLUMN IF NOT EXISTS es_admin_sistema TINYINT(1) NOT NULL DEFAULT 0;

-- Rol Administrador (por si no existe).
INSERT INTO tipos_empleados (descripcion)
SELECT 'Administrador' FROM DUAL
 WHERE NOT EXISTS (SELECT 1 FROM tipos_empleados WHERE UPPER(descripcion) = 'ADMINISTRADOR');

SET @rol_admin = (SELECT MIN(id) FROM tipos_empleados WHERE UPPER(descripcion) = 'ADMINISTRADOR');

-- Administrador del sistema (queda en la empresa 1, Casa Central).
INSERT INTO empleados (nombre, correo, password_hash, id_tipo_empleado, activo, id_empresa, id_sucursal, es_admin_sistema)
SELECT 'Administrador del Sistema', 'sistema@taller.com', 'pbkdf2$100000$uVYX0d2nYXwLXbqRiUtYbA==$wIkg9PUl+nUnr9hMUWfeFNTY0A5Y1YXOkCKu45SkY1k=', @rol_admin, 1, e.id,
       (SELECT MIN(s.id) FROM sucursales s WHERE s.id_empresa = e.id), 1
  FROM empresas e
 WHERE e.id = 1 AND EXISTS (SELECT 1 FROM sucursales s WHERE s.id_empresa = e.id)
ON DUPLICATE KEY UPDATE password_hash = VALUES(password_hash), id_tipo_empleado = @rol_admin,
                        activo = 1, es_admin_sistema = VALUES(es_admin_sistema);

-- Administrador de cada empresa (queda en la Casa Central de su empresa).
INSERT INTO empleados (nombre, correo, password_hash, id_tipo_empleado, activo, id_empresa, id_sucursal, es_admin_sistema)
SELECT 'Admin Taller El Pistón', 'admin.piston@taller.com', 'pbkdf2$100000$FkYxb7NqArnDRLFHnSELTQ==$BZeic9M8GVUn2HoEgSq2vnlZPGkb661f2c6FEUTvd9w=', @rol_admin, 1, e.id,
       (SELECT MIN(s.id) FROM sucursales s WHERE s.id_empresa = e.id), 0
  FROM empresas e
 WHERE e.id = 1 AND EXISTS (SELECT 1 FROM sucursales s WHERE s.id_empresa = e.id)
ON DUPLICATE KEY UPDATE password_hash = VALUES(password_hash), id_tipo_empleado = @rol_admin,
                        activo = 1, es_admin_sistema = VALUES(es_admin_sistema);
INSERT INTO empleados (nombre, correo, password_hash, id_tipo_empleado, activo, id_empresa, id_sucursal, es_admin_sistema)
SELECT 'Admin Auto Service Guaraní', 'admin.guarani@taller.com', 'pbkdf2$100000$GO5Vl0Rd2LzMQ9l+RmvWnw==$7E/REUz4rPbw25rEVDnMKm6dGJ5U2S3PLAgpx0BIM2I=', @rol_admin, 1, e.id,
       (SELECT MIN(s.id) FROM sucursales s WHERE s.id_empresa = e.id), 0
  FROM empresas e
 WHERE e.id = 2 AND EXISTS (SELECT 1 FROM sucursales s WHERE s.id_empresa = e.id)
ON DUPLICATE KEY UPDATE password_hash = VALUES(password_hash), id_tipo_empleado = @rol_admin,
                        activo = 1, es_admin_sistema = VALUES(es_admin_sistema);
INSERT INTO empleados (nombre, correo, password_hash, id_tipo_empleado, activo, id_empresa, id_sucursal, es_admin_sistema)
SELECT 'Admin Mecánica Rápida del Este', 'admin.este@taller.com', 'pbkdf2$100000$cDWgpF5RU//Vdc9B6J2v2w==$CufNHXyZwcxYrdDfFY3A/00Ag1Ymn4HRAGvFeNS7KLA=', @rol_admin, 1, e.id,
       (SELECT MIN(s.id) FROM sucursales s WHERE s.id_empresa = e.id), 0
  FROM empresas e
 WHERE e.id = 3 AND EXISTS (SELECT 1 FROM sucursales s WHERE s.id_empresa = e.id)
ON DUPLICATE KEY UPDATE password_hash = VALUES(password_hash), id_tipo_empleado = @rol_admin,
                        activo = 1, es_admin_sistema = VALUES(es_admin_sistema);

-- Control: lista los administradores creados.
SELECT em.id, em.correo, em.nombre, e.nombre AS empresa, s.nombre AS sucursal, em.es_admin_sistema
  FROM empleados em
  JOIN empresas e   ON e.id = em.id_empresa
  JOIN sucursales s ON s.id = em.id_sucursal
 WHERE em.correo LIKE '%@taller.com'
 ORDER BY em.es_admin_sistema DESC, e.id;
