-- MySQL / MariaDB
-- Spoustet rucne nad vsemi databazemi (EF migrace k tomu neni).
-- Sloupec doPokladny je nove zpusob platby: 0 = zadna, 1 = hotove, 2 = karta, 3 = ucet.
-- Platby z banky / Pays (ZBanky = 1) dostanou hodnotu 3.

UPDATE `spin_user_transakce` SET `doPokladny` = 3 WHERE `ZBanky` = 1;
