-- MySQL / MariaDB
-- Tabulka evidovanych trzeb EET. Spoustet rucne nad vsemi databazemi (EF migrace k tomu neni).
-- Stav: 0 = ceka na odeslani, 1 = odeslano (ma POK), 2 = chyba (EET zpravu odmitlo).

CREATE TABLE IF NOT EXISTS `spin_eet_trzba` (
    `Id` int NOT NULL AUTO_INCREMENT,
    `TransakceId` int NOT NULL,
    `UserId` int NOT NULL,
    `PobockaId` int NOT NULL,
    `Eic` varchar(12) NOT NULL,
    `IdJednotky` int NOT NULL,
    `IdPokl` varchar(20) NOT NULL,
    `PoradCis` varchar(25) NOT NULL,
    `DatTrzby` datetime(6) NOT NULL,
    `CelkTrzba` decimal(12,2) NOT NULL,
    `UrcenoCerpZuct` decimal(12,2) NULL,
    `CerpZuct` decimal(12,2) NULL,
    `Prostredi` varchar(16) NOT NULL,
    `Stav` int NOT NULL,
    `Pok` varchar(39) NULL,
    `Uuid` varchar(36) NULL,
    `Attempts` int NOT NULL,
    `KodChyby` int NULL,
    `Error` varchar(2000) NULL,
    `Varovani` varchar(2000) NULL,
    `CreatedAt` datetime(6) NOT NULL,
    `LastAttemptAt` datetime(6) NULL,
    `PrijatoAt` datetime(6) NULL,
    CONSTRAINT `PK_spin_eet_trzba` PRIMARY KEY (`Id`),
    KEY `IX_spin_eet_trzba_TransakceId` (`TransakceId`),
    KEY `IX_spin_eet_trzba_Stav_LastAttemptAt` (`Stav`, `LastAttemptAt`)
) CHARACTER SET=utf8mb4;
