-- Image branch (S-044): every product created during the scenario gets one product-level image, so the client order list
-- (SimpleOrderResource media) renders instead of failing on a product without media. Scenarios cannot upload files.
CREATE TRIGGER golden_product_media AFTER INSERT ON products FOR EACH ROW INSERT INTO product_media (product_id, media, media_type, `option`, created_at, updated_at) VALUES (NEW.id, 'golden.png', 'image', 'product', NOW(), NOW());
