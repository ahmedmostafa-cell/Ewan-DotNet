CREATE TABLE parity_probe (
  id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
  d DATETIME NULL,
  e ENUM('pending','done') NOT NULL DEFAULT 'pending',
  s VARCHAR(5) COLLATE utf8mb3_unicode_ci NULL,
  t VARCHAR(50) COLLATE utf8mb3_unicode_ci NULL,
  f DOUBLE(8,2) NULL,
  g INT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb3 COLLATE=utf8mb3_unicode_ci
