-- =====================================================================================================
-- Ewan golden seed snapshot "full" (S-004). Hand-built, realistic, internally consistent. NO production data.
-- All seeded users share the TEST-ONLY password "Seed-Only-Pass1" (bcrypt, cost 10 = Laravel's rounds).
-- Users:  1 superadmin · 2 admin (role 1) · 3 client Ahmed · 4 client Sara · 5 provider Store One
--         6 provider Store Two · 7 provider (registration step 1) · 8 banned client · 9 inactive client
-- Orders (client 3 / provider 5): one per stored status. Overlays (full+<name>.sql) switch setting branches.
-- NOTE: the notifications.data layouts below are ILLUSTRATIVE (from analysis 06 §4). Read-side goldens (S-051)
--       must use notifications created by recorded Laravel actions, not these rows.
-- =====================================================================================================
SET FOREIGN_KEY_CHECKS=0;
SET @pw = '$2y$10$0gBk3xATLHHmUDf01fMJH.v2twxDiR/k2oVwl5u69s14Skag4yA06';
SET @t = '2025-03-01 09:00:00';

-- ---------------------------------------------------------------- locations
INSERT INTO countries (id, phone_code, short_name, show_phonecode, flag, phone_number_limit, continent, created_at, updated_at) VALUES
  (1, '966', 'SA', '+966', NULL, '9', 'asia', '2025-01-01 10:00:00', '2025-01-01 10:00:00'),
  (2, '20', 'EG', '+20', NULL, '10', 'africa', '2025-01-02 10:00:00', '2025-01-02 10:00:00');
INSERT INTO country_translations (id, country_id, name, slug, currency, nationality, locale) VALUES
  (1, 1, 'السعودية', 'saudi', 'ريال', 'سعودي', 'ar'), (2, 1, 'Saudi Arabia', 'saudi', 'SAR', 'Saudi', 'en'),
  (3, 2, 'مصر', 'egypt', 'جنيه', 'مصري', 'ar'), (4, 2, 'Egypt', 'egypt', 'EGP', 'Egyptian', 'en');
INSERT INTO cities (id, country_id, postal_code, short_name, is_shipping, shipping_price, created_at, updated_at) VALUES
  (1, 1, '11564', 'RUH', 1, 20, @t, @t), (2, 1, '21577', 'JED', 1, 35, @t, @t), (3, 2, '11511', 'CAI', 0, 0, @t, @t);
INSERT INTO city_translations (id, city_id, name, slug, locale) VALUES
  (1, 1, 'الرياض', 'riyadh', 'ar'), (2, 1, 'Riyadh', 'riyadh', 'en'), (3, 2, 'جدة', 'jeddah', 'ar'),
  (4, 2, 'Jeddah', 'jeddah', 'en'), (5, 3, 'القاهرة', 'cairo', 'ar'), (6, 3, 'Cairo', 'cairo', 'en');
INSERT INTO districts (id, city_id, area, lat, lng, location, postal_code, short_name, created_at, updated_at) VALUES
  (1, 1, ST_GeomFromText('POLYGON((46.60 24.70, 46.80 24.70, 46.80 24.90, 46.60 24.90, 46.60 24.70))'), 24.8, 46.7, 'North Riyadh', '13321', 'NR', @t, @t),
  (2, 1, NULL, 24.6, 46.7, 'South Riyadh', '14321', 'SR', @t, @t);
INSERT INTO district_translations (id, district_id, name, slug, locale) VALUES
  (1, 1, 'شمال الرياض', 'north-riyadh', 'ar'), (2, 1, 'North Riyadh', 'north-riyadh', 'en'),
  (3, 2, 'جنوب الرياض', 'south-riyadh', 'ar'), (4, 2, 'South Riyadh', 'south-riyadh', 'en');

-- ---------------------------------------------------------------- access control (admin sidebar tree)
INSERT INTO roles (id, created_at, updated_at) VALUES (1, @t, @t), (2, @t, @t);
INSERT INTO role_translations (id, role_id, name, slug, `desc`, locale) VALUES
  (1, 1, 'مدير', 'manager', 'إدارة المتجر', 'ar'), (2, 1, 'Manager', 'manager', 'Store management', 'en'),
  (3, 2, 'دعم', 'support', NULL, 'ar'), (4, 2, 'Support', 'support', NULL, 'en');
INSERT INTO permission_labels (id, `key`, icon, created_at, updated_at) VALUES (1, 'settings', 'fa-cog', @t, @t), (2, 'users', 'fa-users', @t, @t);
INSERT INTO permission_label_translations (id, name, locale, permission_label_id) VALUES
  (1, 'الإعدادات', 'ar', 1), (2, 'Settings', 'en', 1), (3, 'المستخدمين', 'ar', 2), (4, 'Users', 'en', 2);
INSERT INTO permission_categories (id, permission_label_id, icon, `key`, created_at, updated_at) VALUES
  (1, 1, 'fa-globe', 'countries', @t, @t), (2, 2, 'fa-user', 'clients', @t, @t);
INSERT INTO permission_category_translations (id, name, locale, permission_category_id) VALUES
  (1, 'الدول', 'ar', 1), (2, 'Countries', 'en', 1), (3, 'العملاء', 'ar', 2), (4, 'Clients', 'en', 2);
INSERT INTO permissions (id, created_at, updated_at, front_route_name, back_route_name, icon, show_in_side_bar, is_control_permission, permission_category_id) VALUES
  (1, @t, @t, 'countries.index', 'countries.index', 'fa-list', 1, 0, 1),
  (2, @t, @t, 'countries.create', 'countries.store', 'fa-plus', 0, 1, 1),
  (3, @t, @t, 'clients.index', 'clients.index', 'fa-list', 1, 0, 2);
INSERT INTO permission_translations (id, title, locale, permission_id) VALUES
  (1, 'عرض الدول', 'ar', 1), (2, 'View countries', 'en', 1), (3, 'إضافة دولة', 'ar', 2), (4, 'Add country', 'en', 2),
  (5, 'عرض العملاء', 'ar', 3), (6, 'View clients', 'en', 3);
INSERT INTO permission_role (id, role_id, permission_id, created_at, updated_at) VALUES (1, 1, 1, @t, @t), (2, 1, 2, @t, @t), (3, 1, 3, @t, @t), (4, 2, 3, @t, @t);

-- ---------------------------------------------------------------- users, profiles, providers, devices
INSERT INTO users (id, full_name, email, email_verified_at, phone_verified_at, password, phone_code, phone, image, is_active, is_admin_active_user, is_ban, ban_reason, verified_code, user_type, gender, register_complete_step, role_id, locale, created_at, updated_at) VALUES
  (1, 'Super Admin', 'super@ewan.test', @t, @t, @pw, '966', '500000001', NULL, 1, 1, 0, NULL, NULL, 'superadmin', 'male', 1, NULL, 'ar', @t, @t),
  (2, 'Mona Admin', 'mona@ewan.test', @t, @t, @pw, '966', '500000002', NULL, 1, 1, 0, NULL, NULL, 'admin', 'female', 1, 1, 'en', @t, @t),
  (3, 'Ahmed Client', 'ahmed@ewan.test', NULL, @t, @pw, '966', '500000003', NULL, 1, 1, 0, NULL, NULL, 'client', 'male', 1, NULL, 'ar', @t, @t),
  (4, 'Sara Client', NULL, NULL, @t, @pw, '966', '500000004', NULL, 1, 1, 0, NULL, NULL, 'client', 'female', 1, NULL, 'en', @t, @t),
  (5, 'Store One Owner', 'store1@ewan.test', @t, @t, @pw, '966', '500000005', NULL, 1, 1, 0, NULL, NULL, 'provider', 'male', 1, NULL, 'ar', @t, @t),
  (6, 'Store Two Owner', 'store2@ewan.test', @t, @t, @pw, '966', '500000006', NULL, 1, 1, 0, NULL, NULL, 'provider', 'female', 1, NULL, 'en', @t, @t),
  (7, 'Pending Store', 'pending@ewan.test', NULL, NULL, @pw, '966', '500000007', NULL, 0, 1, 0, NULL, '1111', 'provider', 'male', 1, NULL, 'ar', @t, @t),
  (8, 'Banned Client', NULL, NULL, @t, @pw, '966', '500000008', NULL, 1, 1, 1, 'Abuse', NULL, 'client', 'male', 1, NULL, 'ar', @t, @t),
  (9, 'Inactive Client', NULL, NULL, NULL, @pw, '966', '500000009', NULL, 0, 1, 0, NULL, '1111', 'client', 'female', 1, NULL, 'ar', @t, @t);
INSERT INTO profiles (id, city_id, country_id, user_id, lat, lng, location_description, last_login_at, created_at, updated_at, is_allow_notification) VALUES
  (1, 1, 1, 3, 24.7136, 46.6753, 'Olaya, Riyadh', @t, @t, @t, 1), (2, 2, 1, 4, 21.5433, 39.1728, 'Jeddah', NULL, @t, @t, 0),
  (3, 1, 1, 5, 24.75, 46.7, 'Store One HQ', NULL, @t, @t, 1), (4, 1, 1, 6, 24.65, 46.72, 'Store Two HQ', NULL, @t, @t, 1),
  (5, 1, 1, 8, NULL, NULL, NULL, NULL, @t, @t, 1), (6, 1, 1, 9, NULL, NULL, NULL, NULL, @t, @t, 1);
INSERT INTO providers (id, user_id, store_name, email, phone_code, phone, country_id, city_id, district_id, location_instruction, lat, lng, location_description, is_open, created_at, updated_at) VALUES
  (1, 5, 'Store One', 'store1@ewan.test', '966', '500000005', 1, 1, 1, 'Gate 2', 24.75, 46.7, 'Store One HQ', 1, @t, @t),
  (2, 6, 'Store Two', 'store2@ewan.test', '966', '500000006', 1, 1, 2, NULL, 24.65, 46.72, 'Store Two HQ', 0, @t, @t),
  (3, 7, NULL, 'pending@ewan.test', '966', '500000007', 1, 1, NULL, NULL, NULL, NULL, NULL, 1, @t, @t);
INSERT INTO devices (id, device_token, type, user_id, created_at, updated_at) VALUES
  (1, 'fcm-token-ahmed-android', 'android', 3, @t, @t), (2, 'fcm-token-store-one-ios', 'ios', 5, @t, @t);
INSERT INTO social_logins (id, user_id, provider_type, provider_id, created_at, updated_at) VALUES (1, 4, 'google', 'google-sara-1', @t, @t);
INSERT INTO update_phones (id, phone, phone_code, code, verified_at, added_by_id, created_at, updated_at) VALUES (1, '500000099', '966', '1111', NULL, 3, @t, @t);
INSERT INTO addresses (id, user_id, full_name, name, phone_code, phone, lat, lng, location_description, note, city_id, country_id, postal_code, is_default, created_at, updated_at) VALUES
  (1, 3, 'Ahmed Client', 'Home', '966', '500000003', 24.7136, 46.6753, 'Olaya St', 'Ring twice', 1, 1, '11564', 1, @t, @t),
  (2, 3, 'Ahmed Client', 'Work', '966', '500000003', 24.6877, 46.7219, 'King Fahd Rd', NULL, 1, 1, '11564', 0, @t, @t),
  (3, 4, 'Sara Client', 'Home', '966', '500000004', 21.5433, 39.1728, 'Corniche', NULL, 2, 1, '21577', 1, @t, @t);
INSERT INTO app_media (id, app_mediaable_type, app_mediaable_id, media, media_type, `option`, created_at, updated_at) VALUES
  (1, 'App\\Models\\User', 3, 'ahmedavatarahmedavatarahmedavatar0000001.jpg', 'image', 'avatar', @t, @t);

-- ---------------------------------------------------------------- wallets
INSERT INTO wallets (id, user_id, balance, created_at, updated_at) VALUES
  (1, 3, 250.5, @t, @t), (2, 4, 0, @t, @t), (3, 5, 1200, @t, @t), (4, 6, 15, @t, @t);
INSERT INTO wallet_transactions (id, user_id, wallet_id, balance_before, balance_after, amount, type, transaction_id, bank_data, added_by, created_at, updated_at) VALUES
  (1, 3, 1, 0, 300, 300, 'charge', 'chg_test_0001', NULL, NULL, '2025-03-02 10:00:00', '2025-03-02 10:00:00'),
  (2, 3, 1, 300, 250.5, 49.5, 'withdrawal', NULL, NULL, NULL, '2025-03-03 10:00:00', '2025-03-03 10:00:00'),
  (3, 5, 3, 0, 1200, 1200, 'charge', NULL, NULL, 1, '2025-03-04 10:00:00', '2025-03-04 10:00:00');
INSERT INTO withdrawals (id, user_id, bank_name, branch, city, account_number, iban, amount, status, rejected_reason, currency, admin_id, created_at, updated_at) VALUES
  (1, 5, 'Al Rajhi', 'Olaya', 'Riyadh', '1234567890', 'SA0380000000608010167519', '500', 'pending', NULL, 'SAR', NULL, @t, @t),
  (2, 5, 'Al Rajhi', 'Olaya', 'Riyadh', '1234567890', 'SA0380000000608010167519', '200', 'accepted', NULL, 'SAR', 1, '2025-02-01 10:00:00', '2025-02-02 10:00:00'),
  (3, 6, 'SNB', NULL, 'Riyadh', '5555', NULL, '100', 'rejected', 'Invalid IBAN', 'SAR', 1, '2025-02-01 10:00:00', '2025-02-02 10:00:00');

-- ---------------------------------------------------------------- settings (baseline branch)
INSERT INTO settings (id, `key`, value, created_at, updated_at) VALUES
  (1, 'use_sms_service', 'disable', @t, @t), (2, 'sms_provider', 'oursms', @t, @t), (3, 'verification_type', 'phone', @t, @t),
  (4, 'max_charge', '5000', @t, @t), (5, 'min_provider_wallet', '0', @t, @t), (6, 'shipping_on', 'distance', @t, @t),
  (7, 'shipping_price', '20', @t, @t), (8, 'total_product_for_discount_shipping', '500', @t, @t), (9, 'app_percentage', '15', @t, @t),
  (10, 'vat_percentage', '15', @t, @t), (11, 'tax', '15', @t, @t), (12, 'allowed_days_for_return', '7', @t, @t),
  (13, 'amount_of_on_account_for_user', '100', @t, @t), (14, 'register_in_elm', 'disable', @t, @t), (15, 'logo', 'logo.png', @t, @t),
  (16, 'project_name', 'Ewan', @t, @t), (17, 'phones', '["0500000000","0110000000"]', @t, @t), (18, 'email', 'info@ewan.test', @t, @t),
  (19, 'whatsapp', '966500000000', @t, @t), (20, 'twitter', 'https://x.com/ewan', @t, @t), (21, 'instagram', 'https://instagram.com/ewan', @t, @t),
  (22, 'facebook', 'https://facebook.com/ewan', @t, @t), (23, 'youtube', NULL, @t, @t), (24, 'tik_tok', NULL, @t, @t), (25, 'snapchat', NULL, @t, @t),
  (26, 'ios_link', 'https://apps.apple.com/app/ewan', @t, @t), (27, 'android_link', 'https://play.google.com/store/apps/details?id=ewan', @t, @t),
  (28, 'lat', '24.7136', @t, @t), (29, 'lng', '46.6753', @t, @t), (30, 'description_location', 'Riyadh', @t, @t);

-- ---------------------------------------------------------------- content pages, sliders, contacts
INSERT INTO abouts (id, uuid, ordering, created_at, updated_at) VALUES (1, 'a1b2c3d4-0000-4000-8000-000000000001', 1, @t, @t);
INSERT INTO about_translations (id, about_id, title, `desc`, slug, locale) VALUES (1, 1, 'من نحن', 'إيوان منصة تسوق', 'about', 'ar'), (2, 1, 'About us', 'Ewan is a marketplace', 'about', 'en');
INSERT INTO terms (id, uuid, ordering, created_at, updated_at) VALUES (1, 'a1b2c3d4-0000-4000-8000-000000000002', 1, @t, @t);
INSERT INTO term_translations (id, term_id, title, `desc`, slug, locale) VALUES (1, 1, 'الشروط', 'نص الشروط', 'terms', 'ar'), (2, 1, 'Terms', 'Terms text', 'terms', 'en');
INSERT INTO privacies (id, uuid, ordering, created_at, updated_at) VALUES (1, 'a1b2c3d4-0000-4000-8000-000000000003', 1, @t, @t);
INSERT INTO privacy_translations (id, privacy_id, title, `desc`, slug, locale) VALUES (1, 1, 'الخصوصية', 'نص الخصوصية', 'privacy', 'ar'), (2, 1, 'Privacy', 'Privacy text', 'privacy', 'en');
INSERT INTO sliders (id, is_active, ordering, link, category_id, product_ids, created_at, updated_at, provider_id, type) VALUES
  (1, 1, 1, NULL, NULL, '[1]', @t, @t, 5, 'provider'), (2, 1, 2, NULL, 1, NULL, @t, @t, NULL, 'category'), (3, 0, 3, 'https://ewan.test', 3, NULL, @t, @t, NULL, 'category');
INSERT INTO slider_translations (id, slider_id, name, `desc`, slug, link_name, locale) VALUES
  (1, 1, 'عروض المتجر', NULL, 's1', NULL, 'ar'), (2, 1, 'Store deals', NULL, 's1', NULL, 'en'),
  (3, 2, 'إلكترونيات', NULL, 's2', NULL, 'ar'), (4, 2, 'Electronics', NULL, 's2', NULL, 'en'),
  (5, 3, 'ملابس', NULL, 's3', 'تسوق', 'ar'), (6, 3, 'Clothes', NULL, 's3', 'Shop', 'en');
INSERT INTO contacts (id, user_id, full_name, type, email, phone_code, phone, title, content, read_at, created_at, updated_at) VALUES
  (1, 3, 'Ahmed Client', 'complaint', 'ahmed@ewan.test', '966', '500000003', 'Late order', 'My order is late', NULL, @t, @t);

-- ---------------------------------------------------------------- catalog reference
INSERT INTO categories (id, is_active, parent_id, ordering, added_by_id, provider_add_product, have_color, have_size, created_at, updated_at) VALUES
  (1, 1, NULL, 1, 1, 1, 1, 0, @t, @t), (2, 1, 1, 1, 1, 1, 1, 0, @t, @t), (3, 1, NULL, 2, 1, 1, 1, 1, @t, @t), (4, 1, 3, 1, 1, 1, 1, 1, @t, @t), (5, 0, NULL, 3, 1, 0, 0, 0, @t, @t);
INSERT INTO category_translations (id, category_id, name, tag, slug, `desc`, locale) VALUES
  (1, 1, 'إلكترونيات', NULL, 'electronics', NULL, 'ar'), (2, 1, 'Electronics', NULL, 'electronics', NULL, 'en'),
  (3, 2, 'جوالات', NULL, 'phones', NULL, 'ar'), (4, 2, 'Phones', NULL, 'phones', NULL, 'en'),
  (5, 3, 'ملابس', NULL, 'clothes', NULL, 'ar'), (6, 3, 'Clothes', NULL, 'clothes', NULL, 'en'),
  (7, 4, 'تيشيرتات', NULL, 't-shirts', NULL, 'ar'), (8, 4, 'T-Shirts', NULL, 't-shirts', NULL, 'en'),
  (9, 5, 'مؤرشف', NULL, 'archived', NULL, 'ar'), (10, 5, 'Archived', NULL, 'archived', NULL, 'en');
INSERT INTO colors (id, hex, ordering, added_by_id, created_at, updated_at) VALUES (1, '#000000', 1, 1, @t, @t), (2, '#FFFFFF', 2, 1, @t, @t);
INSERT INTO color_translations (id, color_id, name, locale) VALUES (1, 1, 'أسود', 'ar'), (2, 1, 'Black', 'en'), (3, 2, 'أبيض', 'ar'), (4, 2, 'White', 'en');
INSERT INTO sizes (id, ordering, added_by_id, created_at, updated_at) VALUES (1, 1, 1, @t, @t), (2, 2, 1, @t, @t);
INSERT INTO size_translations (id, size_id, name, tag, `desc`, locale) VALUES (1, 1, 'صغير', 'S', NULL, 'ar'), (2, 1, 'Small', 'S', NULL, 'en'), (3, 2, 'متوسط', 'M', NULL, 'ar'), (4, 2, 'Medium', 'M', NULL, 'en');
INSERT INTO features (id, is_active, ordering, added_by_id, created_at, updated_at) VALUES (1, 1, 1, 1, @t, @t);
INSERT INTO feature_translations (id, feature_id, name, locale) VALUES (1, 1, 'السعة', 'ar'), (2, 1, 'Storage', 'en');
INSERT INTO feature_values (id, feature_id, created_at, updated_at) VALUES (1, 1, @t, @t), (2, 1, @t, @t);
INSERT INTO feature_value_translations (id, feature_value_id, value, locale) VALUES (1, 1, '128 جيجا', 'ar'), (2, 1, '128GB', 'en'), (3, 2, '256 جيجا', 'ar'), (4, 2, '256GB', 'en');
INSERT INTO category_features (id, category_id, feature_id, created_at, updated_at) VALUES (1, 2, 1, @t, @t);
INSERT INTO category_sizes (id, category_id, size_id, created_at, updated_at) VALUES (1, 4, 1, @t, @t), (2, 4, 2, @t, @t);
INSERT INTO rate_titles (id, created_at, updated_at) VALUES (1, @t, @t), (2, @t, @t);
INSERT INTO rate_title_translations (id, rate_title_id, title, locale) VALUES (1, 1, 'جودة المنتج', 'ar'), (2, 1, 'Product quality', 'en'), (3, 2, 'سرعة التوصيل', 'ar'), (4, 2, 'Delivery speed', 'en');
INSERT INTO reject_reasons (id, type, category_id, created_at, updated_at) VALUES (1, 'client', NULL, @t, @t), (2, 'provider', NULL, @t, @t);
INSERT INTO reject_reason_translations (id, reject_reason_id, name, `desc`, locale) VALUES
  (1, 1, 'غيرت رأيي', NULL, 'ar'), (2, 1, 'Changed my mind', NULL, 'en'), (3, 2, 'نفدت الكمية', NULL, 'ar'), (4, 2, 'Out of stock', NULL, 'en');

-- ---------------------------------------------------------------- products (1 verified phone, 2 verified shirt, 3 pending, 4 pending copy of 1)
INSERT INTO products (id, provider_id, is_active, ordering, number_of_request_for_provider, number_of_request_for_client, added_by_id, rate_avg_for_provider, rate_avg_for_client, code, created_at, updated_at, parent_id, verification_status, verification_date, verification_comment, verified_by) VALUES
  (1, 5, 1, 1, 0, 3, 5, 0, 4.5, 'P-0001', @t, @t, NULL, 'verified', '2025-03-01 12:00:00', NULL, 1),
  (2, 6, 1, 2, 0, 1, 6, 0, 0, 'P-0002', @t, @t, NULL, 'verified', '2025-03-01 12:00:00', NULL, 1),
  (3, 5, 1, 3, 0, 0, 5, 0, 0, 'P-0003', @t, @t, NULL, 'pending', NULL, NULL, NULL),
  (4, 5, 1, 1, 0, 0, 5, 0, 0, 'P-0001', @t, @t, 1, 'pending', NULL, NULL, NULL);
INSERT INTO product_translations (id, product_id, name, `desc`, locale) VALUES
  (1, 1, 'جوال إكس', 'جوال ذكي بشاشة كبيرة', 'ar'), (2, 1, 'Phone X', 'Smartphone with a large screen', 'en'),
  (3, 2, 'تيشيرت قطن', 'قطن مئة بالمئة', 'ar'), (4, 2, 'Cotton T-Shirt', '100% cotton', 'en'),
  (5, 3, 'سماعة', 'سماعة لاسلكية', 'ar'), (6, 3, 'Headset', 'Wireless headset', 'en'),
  (7, 4, 'جوال إكس برو', 'نسخة محدثة', 'ar'), (8, 4, 'Phone X Pro', 'Updated listing', 'en');
INSERT INTO category_products (id, category_id, product_id, created_at, updated_at) VALUES (1, 2, 1, @t, @t), (2, 4, 2, @t, @t), (3, 2, 3, @t, @t), (4, 2, 4, @t, @t);
INSERT INTO product_details (id, product_id, color_id, color_data, size_id, size_data, features, quantity, limit_num, price, offer_price, rate_avg_for_provider, rate_avg_for_client, code, created_at, updated_at) VALUES
  (1, 1, 1, NULL, NULL, NULL, '[1]', 10, 3, 1000, 900, 0, 4.5, 'P-0001-BLK-128', @t, @t),
  (2, 1, 2, NULL, NULL, NULL, '[2]', 0, 3, 1200, NULL, 0, 0, 'P-0001-WHT-256', @t, @t),
  (3, 2, 1, NULL, 2, NULL, NULL, 50, 5, 50, NULL, 0, 0, 'P-0002-BLK-M', @t, @t),
  (4, 3, NULL, NULL, NULL, NULL, NULL, 5, 1, 150, NULL, 0, 0, 'P-0003', @t, @t),
  (5, 4, 1, NULL, NULL, NULL, '[1]', 10, 3, 950, NULL, 0, 0, 'P-0001-BLK-128', @t, @t);
INSERT INTO product_media (id, product_id, product_details_id, color_id, media, media_type, `option`, created_at, updated_at) VALUES
  (1, 1, NULL, NULL, 'phonexmainimagephonexmainimagephonexmai.jpg', 'image', 'product', @t, @t),
  (2, 1, 1, 1, 'phonexblackphonexblackphonexblackphonexb.jpg', 'image', 'product_detail', @t, @t),
  (3, 2, NULL, NULL, 'tshirtmaintshirtmaintshirtmaintshirtmain.jpg', 'image', 'product', @t, @t),
  (4, 2, NULL, NULL, 'tshirtsizeguidetshirtsizeguidetshirtsize.png', 'image', 'size_guide', @t, @t);
INSERT INTO provider_products (id, provider_id, product_id, is_active, ordering, number_of_request, rate_avg, code, created_at, updated_at) VALUES
  (1, 5, 1, 1, 1, 3, 4.5, 'P-0001', @t, @t), (2, 6, 2, 1, 1, 1, 0, 'P-0002', @t, @t), (3, 5, 3, 1, 2, 0, 0, 'P-0003', @t, @t);
INSERT INTO provider_product_details (id, product_id, product_detail_id, provider_id, provider_product_id, number_of_request, rate_avg, quantity, price, is_offer, price_after, percentage, code, created_at, updated_at, limit_num) VALUES
  (1, 1, 1, 5, 1, 3, 4.5, 10, 1000, 1, 900, 10, 'P-0001-BLK-128', @t, @t, 3),
  (2, 1, 2, 5, 1, 0, 0, 0, 1200, 0, 0, 0, 'P-0001-WHT-256', @t, @t, 3),
  (3, 2, 3, 6, 2, 1, 0, 50, 50, 0, 0, 0, 'P-0002-BLK-M', @t, @t, 5),
  (4, 3, 4, 5, 3, 0, 0, 5, 150, 0, 0, 0, 'P-0003', @t, @t, 1);
INSERT INTO provider_categories (id, user_id, category_id, provider_id, added_by_id, created_at, updated_at) VALUES (1, 5, 1, 1, 5, @t, @t), (2, 6, 3, 2, 6, @t, @t);
INSERT INTO category_provider (id, category_id, provider_id) VALUES (1, 2, 5), (2, 4, 6);

-- ---------------------------------------------------------------- coupons
INSERT INTO coupons (id, code, discount_type, discount_amount, max_discount, max_used_num, num_of_used, max_used_for_user, start_at, end_at, is_active, apply_coupon_on, apply_ids, addtion_options, added_by, created_at, updated_at) VALUES
  (1, 'WELCOME10', 'percentage', 10, 100, 1000, 3, 2, '2025-01-01 00:00:00', '2030-12-31 23:59:59', 1, 'all', NULL, NULL, 1, @t, @t),
  (2, 'OLD50', 'value', 50, NULL, 10, 10, 1, '2024-01-01 00:00:00', '2024-12-31 23:59:59', 1, 'all', NULL, NULL, 1, @t, @t),
  (3, 'PHONES5', 'percentage', 5, NULL, 100, 0, 1, '2025-01-01 00:00:00', '2030-12-31 23:59:59', 1, 'special_products', '[1]', 'free_shipping', 1, @t, @t),
  (4, 'OFF', 'value', 20, NULL, 100, 0, 1, '2025-01-01 00:00:00', '2030-12-31 23:59:59', 0, 'all', NULL, NULL, 1, @t, @t);

-- ---------------------------------------------------------------- carts & favourites (client 3 mixed-provider cart; guest cart)
INSERT INTO carts (id, user_id, provider_id, guest_token, created_at, updated_at) VALUES (1, 3, NULL, NULL, @t, @t), (2, NULL, NULL, 'guest-device-0001', @t, @t);
INSERT INTO cart_products (id, provider_id, cart_id, quantity, provider_product_id, provider_product_detail_id, created_at, updated_at) VALUES
  (1, 5, 1, 2, 1, 1, @t, @t), (2, 6, 1, 1, 2, 3, @t, @t), (3, 5, 2, 1, 1, 1, @t, @t);
INSERT INTO favourite_products (id, user_id, guest_token, provider_product_id, provider_product_detail_id, created_at, updated_at) VALUES
  (1, 3, NULL, 1, 1, @t, @t), (2, NULL, 'guest-device-0001', 2, 3, @t, @t);
INSERT INTO searches (id, guest_token, name, created_at, updated_at, user_id) VALUES (1, NULL, 'phone', @t, @t, 3), (2, 'guest-device-0001', 'shirt', @t, @t, NULL);

-- ---------------------------------------------------------------- orders: one per stored status (client 3 → provider 5)
INSERT INTO orders (id, user_id, provider_id, is_payment, transactionId, pay_type, status, address_id, address_data, address_note, order_status_times, provider_reject_reason, user_cancel_reason, note, comment, distance, item_returned, created_at, updated_at, reject_reason_id, match_order_code) VALUES
  (1, 3, 5, 'not_paid', NULL, 'cash', 'pending', 1, NULL, NULL, '[{"pending":"2025-03-05 10:00"}]', NULL, NULL, 'Please call', NULL, 3.2, 0, '2025-03-05 10:00:00', '2025-03-05 10:00:00', NULL, 'M-0001'),
  (2, 3, 5, 'paid', 'tap_src_0002', 'card', 'preparing', 1, NULL, NULL, '[{"pending":"2025-03-05 11:00"}]', NULL, NULL, NULL, NULL, 3.2, 0, '2025-03-05 11:00:00', '2025-03-05 11:10:00', NULL, 'M-0002'),
  (3, 3, 5, 'paid', NULL, 'wallet', 'exit_from_the_store', 1, NULL, NULL, '[{"pending":"2025-03-05 12:00"}]', NULL, NULL, NULL, NULL, 3.2, 0, '2025-03-05 12:00:00', '2025-03-05 12:30:00', NULL, 'M-0003'),
  (4, 3, 5, 'not_paid', NULL, 'cash', 'in_the_way', 2, NULL, NULL, '[{"pending":"2025-03-05 13:00"}]', NULL, NULL, NULL, NULL, 5.0, 0, '2025-03-05 13:00:00', '2025-03-05 13:40:00', NULL, 'M-0004'),
  (5, 3, 5, 'paid', NULL, 'cash', 'delivered', 1, NULL, NULL, '[{"pending":"2025-03-04 10:00"}]', NULL, NULL, NULL, NULL, 3.2, 0, '2025-03-04 10:00:00', '2025-03-04 16:00:00', NULL, 'M-0005'),
  (6, 3, 5, 'paid', NULL, 'card', 'finished', 1, NULL, NULL, '[{"pending":"2025-03-01 10:00"}]', NULL, NULL, NULL, NULL, 3.2, 1, '2025-03-01 10:00:00', '2025-03-02 10:00:00', NULL, 'M-0006'),
  (7, 3, 5, 'not_paid', NULL, 'cash', 'client_cancel', 1, NULL, NULL, '[{"pending":"2025-03-03 10:00"}]', NULL, 'Changed my mind', NULL, NULL, 3.2, 0, '2025-03-03 10:00:00', '2025-03-03 10:05:00', 1, 'M-0007'),
  (8, 3, 5, 'not_paid', NULL, 'cash', 'provider_reject', 1, NULL, NULL, '[{"pending":"2025-03-03 11:00"}]', 'Out of stock', NULL, NULL, NULL, 3.2, 0, '2025-03-03 11:00:00', '2025-03-03 11:05:00', 2, 'M-0008'),
  (9, 3, 5, 'paid', 'tap_src_0009', 'card', 'provider_cancel', 1, NULL, NULL, '[{"pending":"2025-03-03 12:00"}]', NULL, NULL, NULL, NULL, 3.2, 0, '2025-03-03 12:00:00', '2025-03-03 12:20:00', NULL, 'M-0009');
INSERT INTO order_items (id, order_id, provider_product_id, provider_product_detail_id, main_price, quantity, note, have_offer, price, total_price, item_returned, returned_quantity, returned_price, total_price_after_returned, created_at, updated_at)
  SELECT o.id, o.id, 1, 1, 1000, 1, NULL, 1, 900, 900, IF(o.id = 6, 1, 0), IF(o.id = 6, 1, 0), IF(o.id = 6, 900, 0), IF(o.id = 6, 0, 900), o.created_at, o.updated_at FROM orders o;
INSERT INTO order_prices (id, order_id, discount_value, vat_percentage, vat_price, total_item_price_before_discount, total_item_price_after_discount, app_percentage, app_price, shipping_price, total_price, returned_price, total_price_after_returned, created_at, updated_at)
  SELECT o.id, o.id, IF(o.id = 2, 90, 0), 15, 135, 900, IF(o.id = 2, 810, 900), 15, 135, 20, IF(o.id = 2, 965, 1055), IF(o.id = 6, 900, 0), IF(o.id = 6, 155, IF(o.id = 2, 965, 1055)), o.created_at, o.updated_at FROM orders o;
INSERT INTO order_coupons (id, user_id, order_id, coupon_id, order_price_id, coupon_data, coupon_percentage, coupon_price, created_at, updated_at) VALUES
  (1, 3, 2, 1, 2, NULL, 10, 90, '2025-03-05 11:00:00', '2025-03-05 11:00:00');
INSERT INTO return_orders (id, order_id, emoji, text, total_returned_price, created_at, updated_at) VALUES (1, 6, 2, 'Screen was broken', 900, '2025-03-02 12:00:00', '2025-03-02 12:00:00');
INSERT INTO return_order_items (id, return_order_id, item_id, returned_quantity, returned_price, status, reject_reason, created_at, updated_at) VALUES (1, 1, 6, 1, 900, 'pending', NULL, '2025-03-02 12:00:00', '2025-03-02 12:00:00');
INSERT INTO provider_product_rates (id, provider_product_detail_id, order_id, user_id, provider_id, rate_title_id, rate, review, emoji, created_at, updated_at) VALUES
  (1, 1, 6, 3, 5, 1, 4.5, 'Great phone', 5, '2025-03-02 11:00:00', '2025-03-02 11:00:00');

-- ---------------------------------------------------------------- notifications & activity
INSERT INTO notifications (id, type, notifiable_type, notifiable_id, data, read_at, created_at, updated_at) VALUES
  ('0b7f6c1e-0000-4000-8000-000000000001', 'App\\Notifications\\Order\\OrderNotification', 'App\\Models\\User', 5, '{"title":{"ar":"طلب جديد","en":"New order"},"body":{"ar":"لديك طلب جديد","en":"You have a new order"},"key":"order","key_id":1,"order_id":1,"notify_type":"provider"}', NULL, '2025-03-05 10:00:01', '2025-03-05 10:00:01'),
  ('0b7f6c1e-0000-4000-8000-000000000002', 'App\\Notifications\\Order\\OrderNotification', 'App\\Models\\User', 3, '{"title":{"ar":"تم قبول طلبك","en":"Order accepted"},"body":{"ar":"جاري التجهيز","en":"Being prepared"},"key":"order","key_id":2,"order_id":2,"notify_type":"client"}', '2025-03-05 12:00:00', '2025-03-05 11:10:01', '2025-03-05 12:00:00'),
  ('0b7f6c1e-0000-4000-8000-000000000003', 'App\\Notifications\\General\\GeneralNotification', 'App\\Models\\User', 2, '{"title":{"ar":"تنبيه","en":"Notice"},"body":{"ar":"مرحبا","en":"Hello"},"sender_data":"{\\"id\\":1,\\"full_name\\":\\"Super Admin\\"}"}', NULL, '2025-03-05 09:00:00', '2025-03-05 09:00:00');
INSERT INTO loging_actions (id, user_id, link, created_at, updated_at) VALUES (1, 1, '/dashboard/countries', @t, @t);
INSERT INTO loging_action_translations (id, loging_action_id, title, locale) VALUES (1, 1, 'عرض الدول', 'ar'), (2, 1, 'Viewed countries', 'en');

SET FOREIGN_KEY_CHECKS=1;
