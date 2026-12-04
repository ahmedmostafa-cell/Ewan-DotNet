-- Setting branch: commission setting missing (setting() returns false; Laravel stores 0 as app_percentage).
DELETE FROM settings WHERE `key` = 'app_percentage';
