-- Setting branch: shipping priced per city (cities.shipping_price) instead of by distance.
UPDATE settings SET value = 'city' WHERE `key` = 'shipping_on';
