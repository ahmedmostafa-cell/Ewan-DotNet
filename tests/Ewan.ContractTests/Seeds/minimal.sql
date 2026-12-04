-- Minimal seed for S-003 harness proofs. The full realistic snapshot comes in S-004.
SET FOREIGN_KEY_CHECKS=0;
INSERT INTO countries (id, phone_code, short_name, show_phonecode, continent, created_at, updated_at) VALUES
  (1, '966', 'SA', '+966', 'asia', '2025-01-01 10:00:00', '2025-01-01 10:00:00'),
  (2, '20', 'EG', '+20', 'africa', '2025-01-02 10:00:00', '2025-01-02 10:00:00');
INSERT INTO country_translations (id, country_id, name, slug, currency, nationality, locale) VALUES
  (1, 1, 'السعودية', 'saudi', 'ريال', 'سعودي', 'ar'),
  (2, 1, 'Saudi Arabia', 'saudi', 'SAR', 'Saudi', 'en'),
  (3, 2, 'مصر', 'egypt', 'جنيه', 'مصري', 'ar'),
  (4, 2, 'Egypt', 'egypt', 'EGP', 'Egyptian', 'en');
SET FOREIGN_KEY_CHECKS=1;
