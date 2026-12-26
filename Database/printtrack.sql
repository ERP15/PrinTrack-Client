-- MySQL dump 10.13  Distrib 8.0.42, for Win64 (x86_64)
--
-- Host: localhost    Database: printtrackdb
-- ------------------------------------------------------
-- Server version	8.0.42

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `__efmigrationshistory`
--

DROP TABLE IF EXISTS `__efmigrationshistory`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `__efmigrationshistory` (
  `MigrationId` varchar(150) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `ProductVersion` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  PRIMARY KEY (`MigrationId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `__efmigrationshistory`
--

LOCK TABLES `__efmigrationshistory` WRITE;
/*!40000 ALTER TABLE `__efmigrationshistory` DISABLE KEYS */;
INSERT INTO `__efmigrationshistory` VALUES ('20260616115149_AddCategoryIDToInventory','8.0.23'),('20260616120331_UpdateInventoryCascadeDelete','8.0.23'),('20260625161243_AddSalesRelationships','8.0.23');
/*!40000 ALTER TABLE `__efmigrationshistory` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `activitylogs`
--

DROP TABLE IF EXISTS `activitylogs`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `activitylogs` (
  `LogID` int NOT NULL AUTO_INCREMENT,
  `Id` int DEFAULT NULL,
  `Action` varchar(255) DEFAULT NULL,
  `DateTime` datetime DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`LogID`),
  KEY `activitylogs_ibfk_1` (`Id`),
  CONSTRAINT `activitylogs_ibfk_1` FOREIGN KEY (`Id`) REFERENCES `users` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `activitylogs`
--

LOCK TABLES `activitylogs` WRITE;
/*!40000 ALTER TABLE `activitylogs` DISABLE KEYS */;
/*!40000 ALTER TABLE `activitylogs` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `categories`
--

DROP TABLE IF EXISTS `categories`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `categories` (
  `CategoryID` int NOT NULL AUTO_INCREMENT,
  `CategoryName` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  PRIMARY KEY (`CategoryID`)
) ENGINE=InnoDB AUTO_INCREMENT=5 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `categories`
--

LOCK TABLES `categories` WRITE;
/*!40000 ALTER TABLE `categories` DISABLE KEYS */;
INSERT INTO `categories` VALUES (1,'Bond Paper'),(2,'Carbonless Paper'),(3,'Copy Paper'),(4,'Newsprint');
/*!40000 ALTER TABLE `categories` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `inventory`
--

DROP TABLE IF EXISTS `inventory`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `inventory` (
  `ItemID` int NOT NULL AUTO_INCREMENT,
  `ItemName` varchar(100) NOT NULL,
  `Category` varchar(50) DEFAULT NULL,
  `Quantity` int NOT NULL,
  `Unit` varchar(20) DEFAULT NULL,
  `UnitPrice` decimal(10,2) DEFAULT NULL,
  `ReorderLevel` int DEFAULT NULL,
  `Status` enum('Active','Inactive','Discontinued','Low Stock') DEFAULT NULL,
  `DateAdded` datetime DEFAULT CURRENT_TIMESTAMP,
  `Size` varchar(50) DEFAULT NULL,
  `Color` varchar(50) DEFAULT NULL,
  `Layer` varchar(50) DEFAULT NULL,
  `CategoryID` int NOT NULL DEFAULT '1',
  PRIMARY KEY (`ItemID`),
  KEY `FK_Inventory_Category` (`CategoryID`),
  CONSTRAINT `FK_Inventory_Category` FOREIGN KEY (`CategoryID`) REFERENCES `categories` (`CategoryID`)
) ENGINE=InnoDB AUTO_INCREMENT=13 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `inventory`
--

LOCK TABLES `inventory` WRITE;
/*!40000 ALTER TABLE `inventory` DISABLE KEYS */;
INSERT INTO `inventory` VALUES (5,'test','Receipt',55,'60',10.00,12,'Active','0001-01-01 00:00:00',NULL,NULL,NULL,1),(6,'Pencil','Pencil',49,'50',5.00,10,'Active','0001-01-01 00:00:00',NULL,NULL,NULL,1),(7,'Test2','Ink',49,'50',5.00,25,'Active','2026-05-28 11:08:36',NULL,NULL,NULL,1),(8,'test3','Paper',94,'40',1.00,1,'Active','2026-06-15 20:57:38',NULL,NULL,NULL,1),(9,'A4 BOND PAPER','Paper',41,'40',5.00,10,'Active','0001-01-01 00:00:00',NULL,NULL,NULL,1),(10,'A3 PAPER',NULL,46,'50',5.00,10,'Active','0001-01-01 00:00:00',NULL,NULL,NULL,1),(11,'CarbonLodi',NULL,2,'50',5.00,1,'Active','2026-06-16 20:14:09','Long','Yellow','Top White',2),(12,'COLORED BOND PAPER',NULL,82,'50',3.00,20,'Active','2026-06-30 18:28:14','Short','Red',NULL,1);
/*!40000 ALTER TABLE `inventory` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `inventoryusage`
--

DROP TABLE IF EXISTS `inventoryusage`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `inventoryusage` (
  `UsageID` int NOT NULL AUTO_INCREMENT,
  `SaleID` int DEFAULT NULL,
  `ItemID` int DEFAULT NULL,
  `QuantityUsed` int DEFAULT NULL,
  PRIMARY KEY (`UsageID`),
  KEY `SaleID` (`SaleID`),
  KEY `ItemID` (`ItemID`),
  CONSTRAINT `inventoryusage_ibfk_1` FOREIGN KEY (`SaleID`) REFERENCES `sales` (`SaleID`),
  CONSTRAINT `inventoryusage_ibfk_2` FOREIGN KEY (`ItemID`) REFERENCES `inventory` (`ItemID`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `inventoryusage`
--

LOCK TABLES `inventoryusage` WRITE;
/*!40000 ALTER TABLE `inventoryusage` DISABLE KEYS */;
/*!40000 ALTER TABLE `inventoryusage` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `sales`
--

DROP TABLE IF EXISTS `sales`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `sales` (
  `SaleID` int NOT NULL AUTO_INCREMENT,
  `TransactionDate` datetime DEFAULT CURRENT_TIMESTAMP,
  `TotalAmount` decimal(10,2) DEFAULT NULL,
  `ProcessedBy` int DEFAULT NULL,
  `PaymentMethod` varchar(50) DEFAULT NULL,
  `ClientName` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci,
  `DueDate` datetime(6) DEFAULT NULL,
  `PaymentStatus` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL DEFAULT 'Unpaid',
  PRIMARY KEY (`SaleID`),
  KEY `ProcessedBy` (`ProcessedBy`)
) ENGINE=InnoDB AUTO_INCREMENT=50 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `sales`
--

LOCK TABLES `sales` WRITE;
/*!40000 ALTER TABLE `sales` DISABLE KEYS */;
INSERT INTO `sales` VALUES (1,'2026-05-12 17:16:35',6.00,1,'Cash',NULL,NULL,'Unpaid'),(2,'2026-05-12 17:16:41',6.00,1,'Cash',NULL,NULL,'Unpaid'),(3,'2026-05-12 17:16:43',6.00,1,'Cash',NULL,NULL,'Unpaid'),(4,'2026-05-12 17:16:45',6.00,1,'Cash',NULL,NULL,'Unpaid'),(5,'2026-05-12 17:17:27',6.00,1,'Cash',NULL,NULL,'Unpaid'),(6,'2026-05-12 17:20:22',3.00,2,'Cash',NULL,NULL,'Unpaid'),(7,'2026-05-12 18:18:13',6.00,2,'Cash',NULL,NULL,'Unpaid'),(8,'2026-05-18 20:32:15',6.00,2,'Cash',NULL,NULL,'Unpaid'),(9,'2026-05-18 20:32:27',10.00,2,'Cash',NULL,NULL,'Unpaid'),(10,'2026-05-18 20:48:51',21.00,2,'Cash',NULL,NULL,'Unpaid'),(11,'2026-05-18 21:01:33',15.00,2,'Cash',NULL,NULL,'Unpaid'),(12,'2026-05-18 21:10:13',100.00,2,'Cash',NULL,NULL,'Unpaid'),(13,'2026-05-18 21:12:06',295.00,2,'Cash',NULL,NULL,'Unpaid'),(14,'2026-05-18 21:18:37',295.00,2,'Cash',NULL,NULL,'Unpaid'),(15,'2026-05-18 21:30:59',207.00,2,'Cash',NULL,NULL,'Unpaid'),(16,'2026-05-18 21:35:48',710.00,2,'Cash',NULL,NULL,'Unpaid'),(17,'2026-05-18 21:45:40',590.00,2,'Cash',NULL,NULL,'Unpaid'),(22,'2026-05-18 22:10:53',180.00,2,'Cash',NULL,NULL,'Unpaid'),(23,'2026-05-18 22:12:58',410.00,2,'Cash',NULL,NULL,'Unpaid'),(24,'2026-05-18 22:32:52',51.00,2,'Cash',NULL,NULL,'Unpaid'),(25,'2026-05-19 09:22:22',18.00,2,'Cash',NULL,NULL,'Unpaid'),(26,'2026-05-22 17:30:12',40.00,2,'Cash',NULL,NULL,'Unpaid'),(27,'2026-05-28 10:54:06',20.00,2,'Cash',NULL,NULL,'Unpaid'),(28,'2026-06-01 16:10:10',9.00,2,'Cash',NULL,NULL,'Unpaid'),(29,'2026-06-03 11:09:57',12.00,2,'Cash',NULL,NULL,'Unpaid'),(30,'2026-06-15 21:06:25',9.00,6,'Cash',NULL,NULL,'Unpaid'),(31,'2026-06-15 21:06:39',6.00,6,'Cash',NULL,NULL,'Unpaid'),(32,'2026-06-21 22:54:17',290.00,6,'Cash',NULL,NULL,'Unpaid'),(33,'2026-06-21 22:55:18',200.00,6,'Cash',NULL,NULL,'Unpaid'),(34,'2026-06-21 22:57:14',490.00,6,'Cash',NULL,NULL,'Unpaid'),(35,'2026-06-21 23:04:34',495.00,6,'Cash',NULL,NULL,'Unpaid'),(36,'2026-06-21 23:32:52',5.00,6,'Cash',NULL,NULL,'Unpaid'),(37,'2026-06-21 23:54:20',240.00,6,'Cash',NULL,NULL,'Unpaid'),(38,'2026-06-24 12:24:10',30.00,6,'Cash',NULL,NULL,'Unpaid'),(39,'2026-06-29 13:17:47',5.00,6,'Cash',NULL,NULL,'Paid'),(40,'2026-06-29 13:32:24',5.00,6,'Cash',NULL,NULL,'Paid'),(41,'2026-06-29 13:32:32',5.00,6,'GCash',NULL,NULL,'Paid'),(42,'2026-06-29 13:38:56',15.00,6,'Credit','Ivan','2026-07-02 00:00:00.000000','Paid'),(43,'2026-06-30 13:49:55',50.00,6,'Credit','Ivan\'s Shop','2026-07-02 00:00:00.000000','Paid'),(44,'2026-06-30 19:17:38',9.00,6,'Credit','Rommel Company','2026-07-01 00:00:00.000000','Paid'),(45,'2026-07-01 08:26:55',6.00,6,'GCash',NULL,NULL,'Paid'),(46,'2026-07-01 08:30:39',15.00,6,'Credit','Rommel Company ','2026-07-02 00:00:00.000000','Paid'),(47,'2026-07-01 14:45:34',12.00,6,'Credit','Rommel Company','2026-07-03 00:00:00.000000','Paid'),(48,'2026-07-15 16:25:13',12.00,6,'Credit','Rommel Shop','2026-07-31 00:00:00.000000','Paid'),(49,'2026-07-15 16:59:23',15.00,6,'Credit','ivan conpany','2026-07-31 00:00:00.000000','Paid');
/*!40000 ALTER TABLE `sales` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `salesdetails`
--

DROP TABLE IF EXISTS `salesdetails`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `salesdetails` (
  `SalesDetailID` int NOT NULL AUTO_INCREMENT,
  `SaleID` int DEFAULT NULL,
  `Quantity` int DEFAULT NULL,
  `UnitPrice` decimal(10,2) DEFAULT NULL,
  `Subtotal` decimal(10,2) DEFAULT NULL,
  `ItemID` int DEFAULT NULL,
  PRIMARY KEY (`SalesDetailID`),
  KEY `IX_SalesDetails_ItemID` (`ItemID`),
  KEY `IX_SalesDetails_SaleID` (`SaleID`),
  CONSTRAINT `fk_inventory` FOREIGN KEY (`ItemID`) REFERENCES `inventory` (`ItemID`) ON DELETE CASCADE,
  CONSTRAINT `FK_SalesDetails_Inventory_ItemID` FOREIGN KEY (`ItemID`) REFERENCES `inventory` (`ItemID`) ON DELETE CASCADE,
  CONSTRAINT `FK_SalesDetails_Sales_SaleID` FOREIGN KEY (`SaleID`) REFERENCES `sales` (`SaleID`) ON DELETE CASCADE,
  CONSTRAINT `salesdetails_ibfk_1` FOREIGN KEY (`SaleID`) REFERENCES `sales` (`SaleID`)
) ENGINE=InnoDB AUTO_INCREMENT=30 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `salesdetails`
--

LOCK TABLES `salesdetails` WRITE;
/*!40000 ALTER TABLE `salesdetails` DISABLE KEYS */;
INSERT INTO `salesdetails` VALUES (2,22,18,10.00,180.00,5),(3,23,41,10.00,410.00,5),(6,26,8,5.00,40.00,6),(7,27,4,5.00,20.00,6),(11,31,6,1.00,6.00,8),(12,32,58,5.00,290.00,10),(13,33,40,5.00,200.00,10),(14,34,98,5.00,490.00,11),(15,35,99,5.00,495.00,9),(16,36,1,5.00,5.00,9),(17,37,48,5.00,240.00,10),(18,38,6,5.00,30.00,9),(19,39,1,5.00,5.00,6),(20,40,1,5.00,5.00,7),(21,41,1,5.00,5.00,10),(22,42,3,5.00,15.00,10),(23,43,5,10.00,50.00,5),(24,44,3,3.00,9.00,12),(25,45,2,3.00,6.00,12),(26,46,5,3.00,15.00,12),(27,47,4,3.00,12.00,12),(28,48,4,3.00,12.00,12),(29,49,3,5.00,15.00,9);
/*!40000 ALTER TABLE `salesdetails` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `users`
--

DROP TABLE IF EXISTS `users`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `users` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `username` varchar(45) DEFAULT NULL,
  `user_email` varchar(45) DEFAULT NULL,
  `password` varchar(255) DEFAULT NULL,
  `user_role` varchar(45) DEFAULT NULL,
  `passwordResetToken` varchar(255) DEFAULT NULL,
  `passwordResetTokenExpiration` datetime DEFAULT NULL,
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB AUTO_INCREMENT=8 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `users`
--

LOCK TABLES `users` WRITE;
/*!40000 ALTER TABLE `users` DISABLE KEYS */;
INSERT INTO `users` VALUES (1,'admin1','admin@gmail.com','$2a$12$rcqRmPR1Kb1QrVD.wDgHWO0/4q4CJacNRsfgsC6MRTyxNO3rebMEy','Admin',NULL,NULL),(2,'staff1','user@gmail.com','$2a$12$qoHJwWRpYPLvJviiU1hWquLDEqEjRovmjQEavwftmKrQIRdD1hvZq','Staff',NULL,NULL),(3,'ivan','ivan@gmail.com','$2a$11$uLtwhM//yjdno.yaVZTwAeyIV6s.N3lEDHhUskqjsRrFqqp8XEJwy','Admin',NULL,NULL),(4,'rommel','rommel@gmail.com','$2a$11$5uRgWQSdbNaGwWujhaGZp.rPOMo8MaYW9FwCYaCEi/PzjDhFg0jO.','Staff',NULL,NULL),(5,'joshua','joshua@gmail.com','$2a$11$zcpxSzGnWibZZPchP1X0duCcxBBbc0NlGyFghw8e9C9nYrqa2ygpy','Staff',NULL,NULL),(6,'VannyKo','airxfuzion1504@gmail.com','$2a$11$eecWXHmJ56/WyIzMl6eUSuR6PT/d2uBsg09g2dbxnTH8LTQ77ObHS','Staff',NULL,NULL),(7,'Ivan Salazar','rommel25@gmail.com','$2a$11$DFgI/T94EAQ6yow66NhuYey2CG5jMUfuPcDiDiPDjRYLxOSaeVeOq','Staff',NULL,NULL);
/*!40000 ALTER TABLE `users` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-07-22 13:42:14
