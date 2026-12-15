/* Clave de soporte para abrir la configuración de la caja. Solo se guarda el hash (PBKDF2-SHA256).
   El primer Administrador que entre puede cambiarla; cada caja guarda una copia local del hash. */
IF NOT EXISTS (SELECT 1 FROM dbo.pv_Configuracion WHERE Clave = N'Soporte.ClaveHash')
    INSERT dbo.pv_Configuracion (Clave, Valor, Descripcion)
    VALUES (N'Soporte.ClaveHash', N'pbkdf2-sha256$100000$T84Ga2GZ8AfL17bx9v6l9g==$leJDgOODOQo5TJl5WSI7JQidTJJuY5T8pC/EmIjJPO8=', N'Hash de la clave de soporte (no editar a mano)');
