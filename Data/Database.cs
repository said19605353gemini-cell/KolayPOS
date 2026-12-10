using System.Globalization;
using System.Text.Json.Serialization;
using MySqlConnector;

namespace KolayPOS.Data;

public class TableDto
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsOccupied { get; set; }
    public long? ActiveOrderId { get; set; }
    public decimal ActiveTotal { get; set; }
    public int ActiveItemCount { get; set; }
    public bool WaiterCall { get; set; }
    public bool KitchenReady { get; set; }
}

public class MenuItemDto
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }
    public string Station { get; set; } = "Mutfak";
    public bool Available { get; set; } = true;
}

public class OrderItemDto
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long? MenuItemId { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Station { get; set; } = "Mutfak";
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public string Note { get; set; } = "";
    public int BatchNo { get; set; } = 1;
    public string KitchenStatus { get; set; } = "pending"; // pending, preparing, ready
    public bool IsNewAddition { get; set; }
    public string CreatedAt { get; set; } = "";
}

public class OrderDto
{
    public long Id { get; set; }
    public string TableName { get; set; } = "";
    public bool IsQuickSale { get; set; }
    public bool IsSelfService { get; set; }
    public string DiscountType { get; set; } = "percent"; // percent | fixed
    public decimal DiscountValue { get; set; }
    public string TaxType { get; set; } = "percent"; // percent | fixed
    public decimal TaxRate { get; set; }
    public bool TaxIncluded { get; set; } = true;
    public string Status { get; set; } = "open"; // open | paid | cancelled
    public string PaymentMethod { get; set; } = "";
    public decimal PaidAmount { get; set; }
    public string Note { get; set; } = "";
    public bool WaiterCall { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string? ClosedAt { get; set; }

    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public int ItemVarietyCount { get; set; }
    public decimal TotalQuantity { get; set; }
    public int ElapsedMinutes { get; set; }
    public string KitchenOverallStatus { get; set; } = "pending";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PrintStatus { get; set; }
    public List<OrderItemDto> Items { get; set; } = new();
}

public class DraftItemInput
{
    public long? MenuItemId { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Station { get; set; } = "Mutfak";
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; } = 1;
    public string Note { get; set; } = "";
}

public class SendOrderRequest
{
    public long? OrderId { get; set; }
    public string TableName { get; set; } = "";
    public bool IsQuickSale { get; set; }
    public bool IsSelfService { get; set; }
    public string? DiscountType { get; set; }
    public decimal? DiscountValue { get; set; }
    public string? Note { get; set; }
    public List<DraftItemInput> Items { get; set; } = new();
}

public class SelfServiceToggleRequest
{
    public bool IsSelfService { get; set; }
    public string? DiscountType { get; set; }
    public decimal? DiscountValue { get; set; }
}

public class PayOrderRequest
{
    public string PaymentMethod { get; set; } = "Nakit";
    public bool? IsSelfService { get; set; }
    public string? DiscountType { get; set; }
    public decimal? DiscountValue { get; set; }
}

public class DailySummaryDto
{
    public decimal TotalRevenue { get; set; }
    public decimal CashRevenue { get; set; }
    public decimal CardRevenue { get; set; }
    public int PaidOrderCount { get; set; }
    public int OpenOrderCount { get; set; }
    public int SelfServiceCount { get; set; }
    public decimal TotalDiscounts { get; set; }
    public List<OrderDto> RecentPaidOrders { get; set; } = new();
}

public class Database
{
    private readonly string _serverConnectionString;
    private readonly string _connectionString;

    public Database(string serverConnectionString, string databaseConnectionString)
    {
        _serverConnectionString = serverConnectionString;
        _connectionString = databaseConnectionString;

        Initialize();
    }

    private MySqlConnection OpenConnection()
    {
        var conn = new MySqlConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private void Initialize()
    {
        using (var srvConn = new MySqlConnection(_serverConnectionString))
        {
            srvConn.Open();
            using var createDb = srvConn.CreateCommand();
            createDb.CommandText = "CREATE DATABASE IF NOT EXISTS `kolaypos` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
            createDb.ExecuteNonQuery();
        }

        using var conn = OpenConnection();
        var ddlStatements = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS settings (
                `key` VARCHAR(100) NOT NULL PRIMARY KEY,
                `value` TEXT NOT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS tables_list (
                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(120) NOT NULL UNIQUE,
                sort_order INT NOT NULL DEFAULT 0
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS menu_items (
                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(200) NOT NULL,
                category VARCHAR(120) NOT NULL,
                price DECIMAL(10,2) NOT NULL,
                station VARCHAR(60) NOT NULL DEFAULT 'Mutfak',
                available TINYINT(1) NOT NULL DEFAULT 1
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS orders (
                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                table_name VARCHAR(120) NOT NULL,
                is_quick_sale TINYINT(1) NOT NULL DEFAULT 0,
                is_self_service TINYINT(1) NOT NULL DEFAULT 0,
                discount_type VARCHAR(20) NOT NULL DEFAULT 'percent',
                discount_value DECIMAL(10,2) NOT NULL DEFAULT 0,
                tax_type VARCHAR(20) NOT NULL DEFAULT 'percent',
                tax_rate DECIMAL(10,2) NOT NULL DEFAULT 10,
                tax_included TINYINT(1) NOT NULL DEFAULT 1,
                status VARCHAR(20) NOT NULL DEFAULT 'open',
                payment_method VARCHAR(60) NOT NULL DEFAULT '',
                paid_amount DECIMAL(10,2) NOT NULL DEFAULT 0,
                note VARCHAR(500) NOT NULL DEFAULT '',
                waiter_call TINYINT(1) NOT NULL DEFAULT 0,
                created_at VARCHAR(64) NOT NULL,
                updated_at VARCHAR(64) NOT NULL,
                closed_at VARCHAR(64) NULL,
                INDEX idx_orders_status (status),
                INDEX idx_orders_table_status (table_name, status),
                INDEX idx_orders_closed_at (closed_at)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS order_items (
                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                order_id BIGINT NOT NULL,
                menu_item_id BIGINT NULL,
                name VARCHAR(200) NOT NULL,
                category VARCHAR(120) NOT NULL,
                station VARCHAR(60) NOT NULL DEFAULT 'Mutfak',
                unit_price DECIMAL(10,2) NOT NULL,
                quantity DECIMAL(10,2) NOT NULL,
                note VARCHAR(500) NOT NULL DEFAULT '',
                batch_no INT NOT NULL DEFAULT 1,
                kitchen_status VARCHAR(20) NOT NULL DEFAULT 'pending',
                created_at VARCHAR(64) NOT NULL,
                INDEX idx_order_items_order_id (order_id),
                CONSTRAINT fk_order_items_order FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """
        };

        foreach (var sql in ddlStatements)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        SeedDefaults(conn);
    }

    private void SeedDefaults(MySqlConnection conn)
    {
        var defaultSettings = new Dictionary<string, string>
        {
            ["business_name"] = "Lezzet Kafe & Restoran",
            ["tax_type"] = "percent",
            ["tax_rate"] = "10",
            ["tax_included"] = "1",
            ["self_service_discount_type"] = "percent",
            ["self_service_discount_value"] = "10",
            ["admin_pin"] = "",
            ["auto_print_mode"] = "windows",
            ["auto_print_on_pay"] = "1",
            ["auto_print_on_send"] = "1",
            ["printer_name"] = "",
            ["kitchen_printer_name"] = "",
            ["printer_paper_width"] = "80mm"
        };

        foreach (var kv in defaultSettings)
        {
            using var ins = conn.CreateCommand();
            ins.CommandText = "INSERT IGNORE INTO settings (`key`, `value`) VALUES (@k, @v)";
            ins.Parameters.AddWithValue("@k", kv.Key);
            ins.Parameters.AddWithValue("@v", kv.Value);
            ins.ExecuteNonQuery();
        }

        using var checkTables = conn.CreateCommand();
        checkTables.CommandText = "SELECT COUNT(*) FROM tables_list";
        var tableCount = Convert.ToInt32(checkTables.ExecuteScalar());
        if (tableCount == 0)
        {
            var tables = new List<string>();
            for (int i = 1; i <= 12; i++) tables.Add($"Masa {i}");
            for (int i = 1; i <= 4; i++) tables.Add($"Bahçe {i}");

            for (int i = 0; i < tables.Count; i++)
            {
                using var ins = conn.CreateCommand();
                ins.CommandText = "INSERT INTO tables_list (name, sort_order) VALUES (@n, @s)";
                ins.Parameters.AddWithValue("@n", tables[i]);
                ins.Parameters.AddWithValue("@s", i + 1);
                ins.ExecuteNonQuery();
            }
        }

        using var checkMenu = conn.CreateCommand();
        checkMenu.CommandText = "SELECT COUNT(*) FROM menu_items";
        var menuCount = Convert.ToInt32(checkMenu.ExecuteScalar());
        if (menuCount == 0)
        {
            var starters = new (string Name, string Cat, decimal Price, string Station)[]
            {
                ("Mercimek Çorbası", "Çorbalar", 95, "Mutfak"),
                ("Ezogelin Çorbası", "Çorbalar", 95, "Mutfak"),
                ("Adana Kebap", "Ana Yemekler", 340, "Mutfak"),
                ("Urfa Kebap", "Ana Yemekler", 340, "Mutfak"),
                ("Tavuk Şiş", "Ana Yemekler", 260, "Mutfak"),
                ("Izgara Köfte", "Ana Yemekler", 290, "Mutfak"),
                ("Karışık Pide", "Fırın", 240, "Mutfak"),
                ("Kaşarlı Pide", "Fırın", 200, "Mutfak"),
                ("Lahmacun", "Fırın", 110, "Mutfak"),
                ("Patates Kızartması", "Atıştırmalık", 90, "Mutfak"),
                ("Mevsim Salata", "Atıştırmalık", 85, "Mutfak"),
                ("Künefe", "Tatlılar", 180, "Mutfak"),
                ("Fırın Sütlaç", "Tatlılar", 120, "Mutfak"),
                ("Çay", "İçecekler", 25, "Bar"),
                ("Türk Kahvesi", "İçecekler", 65, "Bar"),
                ("Ayran", "İçecekler", 45, "Bar"),
                ("Kutu Kola", "İçecekler", 65, "Bar"),
                ("Su (0.5L)", "İçecekler", 20, "Bar")
            };

            foreach (var item in starters)
            {
                using var ins = conn.CreateCommand();
                ins.CommandText = "INSERT INTO menu_items (name, category, price, station, available) VALUES (@n, @c, @p, @s, 1)";
                ins.Parameters.AddWithValue("@n", item.Name);
                ins.Parameters.AddWithValue("@c", item.Cat);
                ins.Parameters.AddWithValue("@p", item.Price);
                ins.Parameters.AddWithValue("@s", item.Station);
                ins.ExecuteNonQuery();
            }
        }
    }

    public Dictionary<string, string> GetSettings()
    {
        using var conn = OpenConnection();
        return GetSettingsInternal(conn);
    }

    private static Dictionary<string, string> GetSettingsInternal(MySqlConnection conn, MySqlTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT `key`, `value` FROM settings";
        using var reader = cmd.ExecuteReader();
        var dict = new Dictionary<string, string>();
        while (reader.Read())
        {
            dict[reader.GetString(0)] = reader.GetString(1);
        }
        return dict;
    }

    public void SaveSettings(Dictionary<string, string> updates)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        foreach (var kv in updates)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO settings (`key`, `value`) VALUES (@k, @v) ON DUPLICATE KEY UPDATE `value` = VALUES(`value`)";
            cmd.Parameters.AddWithValue("@k", kv.Key);
            cmd.Parameters.AddWithValue("@v", kv.Value ?? "");
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public List<TableDto> GetTablesWithStatus()
    {
        using var conn = OpenConnection();
        var openOrders = GetOrdersInternal(conn, "status = 'open'");
        var orderByTable = openOrders.Where(o => !o.IsQuickSale).GroupBy(o => o.TableName).ToDictionary(g => g.Key, g => g.First());

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, sort_order FROM tables_list ORDER BY sort_order, id";
        using var reader = cmd.ExecuteReader();
        var list = new List<TableDto>();
        while (reader.Read())
        {
            var name = reader.GetString(1);
            var dto = new TableDto
            {
                Id = reader.GetInt64(0),
                Name = name,
                SortOrder = reader.GetInt32(2)
            };

            if (orderByTable.TryGetValue(name, out var activeOrder))
            {
                dto.IsOccupied = true;
                dto.ActiveOrderId = activeOrder.Id;
                dto.ActiveTotal = activeOrder.GrandTotal;
                dto.ActiveItemCount = (int)activeOrder.TotalQuantity;
                dto.WaiterCall = activeOrder.WaiterCall;
                dto.KitchenReady = activeOrder.Items.Count > 0 && activeOrder.Items.All(i => i.KitchenStatus == "ready");
            }

            list.Add(dto);
        }
        return list;
    }

    public TableDto AddTable(string name)
    {
        var trimmed = name.Trim();
        using var conn = OpenConnection();
        using var maxCmd = conn.CreateCommand();
        maxCmd.CommandText = "SELECT COALESCE(MAX(sort_order), 0) + 1 FROM tables_list";
        var nextSort = Convert.ToInt32(maxCmd.ExecuteScalar());

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO tables_list (name, sort_order) VALUES (@n, @s)";
        cmd.Parameters.AddWithValue("@n", trimmed);
        cmd.Parameters.AddWithValue("@s", nextSort);
        cmd.ExecuteNonQuery();
        var id = cmd.LastInsertedId;

        return new TableDto { Id = id, Name = trimmed, SortOrder = nextSort };
    }

    public bool DeleteTable(long id)
    {
        using var conn = OpenConnection();
        using var nameCmd = conn.CreateCommand();
        nameCmd.CommandText = "SELECT name FROM tables_list WHERE id = @id";
        nameCmd.Parameters.AddWithValue("@id", id);
        var name = nameCmd.ExecuteScalar() as string;
        if (name == null) return false;

        using var openCheck = conn.CreateCommand();
        openCheck.CommandText = "SELECT COUNT(*) FROM orders WHERE table_name = @n AND status = 'open'";
        openCheck.Parameters.AddWithValue("@n", name);
        if (Convert.ToInt32(openCheck.ExecuteScalar()) > 0) return false;

        using var del = conn.CreateCommand();
        del.CommandText = "DELETE FROM tables_list WHERE id = @id";
        del.Parameters.AddWithValue("@id", id);
        return del.ExecuteNonQuery() > 0;
    }

    public List<MenuItemDto> GetMenuItems(bool includeUnavailable = false)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = includeUnavailable
            ? "SELECT id, name, category, price, station, available FROM menu_items ORDER BY category, name"
            : "SELECT id, name, category, price, station, available FROM menu_items WHERE available = 1 ORDER BY category, name";
        using var reader = cmd.ExecuteReader();
        var list = new List<MenuItemDto>();
        while (reader.Read())
        {
            list.Add(new MenuItemDto
            {
                Id = reader.GetInt64(0),
                Name = reader.GetString(1),
                Category = reader.GetString(2),
                Price = reader.GetDecimal(3),
                Station = reader.GetString(4),
                Available = ReadBool(reader, 5)
            });
        }
        return list;
    }

    public MenuItemDto UpsertMenuItem(MenuItemDto dto)
    {
        using var conn = OpenConnection();
        var station = string.IsNullOrWhiteSpace(dto.Station) ? "Mutfak" : dto.Station.Trim();
        if (dto.Id > 0)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE menu_items SET name = @n, category = @c, price = @p, station = @s, available = @a WHERE id = @id";
            cmd.Parameters.AddWithValue("@id", dto.Id);
            cmd.Parameters.AddWithValue("@n", dto.Name.Trim());
            cmd.Parameters.AddWithValue("@c", dto.Category.Trim());
            cmd.Parameters.AddWithValue("@p", dto.Price);
            cmd.Parameters.AddWithValue("@s", station);
            cmd.Parameters.AddWithValue("@a", dto.Available ? 1 : 0);
            cmd.ExecuteNonQuery();
            return dto;
        }
        else
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO menu_items (name, category, price, station, available) VALUES (@n, @c, @p, @s, @a)";
            cmd.Parameters.AddWithValue("@n", dto.Name.Trim());
            cmd.Parameters.AddWithValue("@c", dto.Category.Trim());
            cmd.Parameters.AddWithValue("@p", dto.Price);
            cmd.Parameters.AddWithValue("@s", station);
            cmd.Parameters.AddWithValue("@a", dto.Available ? 1 : 0);
            cmd.ExecuteNonQuery();
            dto.Id = cmd.LastInsertedId;
            return dto;
        }
    }

    public bool DeleteMenuItem(long id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM menu_items WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public bool ToggleMenuItemAvailability(long id, bool available)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE menu_items SET available = @a WHERE id = @id";
        cmd.Parameters.AddWithValue("@a", available ? 1 : 0);
        cmd.Parameters.AddWithValue("@id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public OrderDto? MoveOrderToTable(long orderId, string targetTableName)
    {
        var target = targetTableName.Trim();
        if (string.IsNullOrWhiteSpace(target)) return null;

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        using var chk = conn.CreateCommand();
        chk.Transaction = tx;
        chk.CommandText = "SELECT COUNT(*) FROM orders WHERE table_name = @t AND status = 'open' AND id != @oid";
        chk.Parameters.AddWithValue("@t", target);
        chk.Parameters.AddWithValue("@oid", orderId);
        if (Convert.ToInt32(chk.ExecuteScalar()) > 0)
            return null;

        using var upd = conn.CreateCommand();
        upd.Transaction = tx;
        upd.CommandText = "UPDATE orders SET table_name = @t, is_quick_sale = 0, updated_at = @now WHERE id = @oid AND status = 'open'";
        upd.Parameters.AddWithValue("@t", target);
        upd.Parameters.AddWithValue("@now", DateTime.Now.ToString("O"));
        upd.Parameters.AddWithValue("@oid", orderId);
        if (upd.ExecuteNonQuery() == 0)
            return null;

        tx.Commit();
        return GetOrderById(orderId);
    }

    public List<OrderDto> GetOpenOrders()
    {
        using var conn = OpenConnection();
        return GetOrdersInternal(conn, "status = 'open'");
    }

    public List<OrderDto> GetKitchenOrders()
    {
        using var conn = OpenConnection();
        var orders = GetOrdersInternal(conn, "status != 'cancelled' AND EXISTS (SELECT 1 FROM order_items oi WHERE oi.order_id = orders.id AND oi.kitchen_status != 'ready')");
        return orders.OrderBy(o => o.CreatedAt).ToList();
    }

    public OrderDto? GetOrderById(long id)
    {
        using var conn = OpenConnection();
        return GetOrdersInternal(conn, "id = @id", new Dictionary<string, object> { ["@id"] = id }).FirstOrDefault();
    }

    public OrderDto? GetOpenOrderByTable(string tableName)
    {
        using var conn = OpenConnection();
        return GetOrdersInternal(conn, "table_name = @t AND status = 'open'", new Dictionary<string, object> { ["@t"] = tableName }).FirstOrDefault();
    }

    public OrderDto SendOrder(SendOrderRequest req)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        var settings = GetSettingsInternal(conn, tx);
        var now = DateTime.Now.ToString("O");

        long orderId = req.OrderId ?? 0;
        if (orderId <= 0 && !req.IsQuickSale && !string.IsNullOrWhiteSpace(req.TableName))
        {
            using var findCmd = conn.CreateCommand();
            findCmd.Transaction = tx;
            findCmd.CommandText = "SELECT id FROM orders WHERE table_name = @t AND status = 'open' LIMIT 1";
            findCmd.Parameters.AddWithValue("@t", req.TableName.Trim());
            var found = findCmd.ExecuteScalar();
            if (found != null && found != DBNull.Value)
                orderId = Convert.ToInt64(found);
        }

        string tableName = req.IsQuickSale
            ? (string.IsNullOrWhiteSpace(req.TableName) ? $"Gel-Al #{DateTime.Now:HHmmss}" : req.TableName.Trim())
            : req.TableName.Trim();

        string discType = !string.IsNullOrWhiteSpace(req.DiscountType)
            ? req.DiscountType!
            : settings.GetValueOrDefault("self_service_discount_type", "percent");

        decimal discVal = req.DiscountValue ?? ParseDecimal(settings.GetValueOrDefault("self_service_discount_value", "10"), 10);
        string taxType = settings.GetValueOrDefault("tax_type", "percent");
        decimal taxRate = ParseDecimal(settings.GetValueOrDefault("tax_rate", "10"), 10);
        bool taxInc = settings.GetValueOrDefault("tax_included", "1") == "1";

        if (orderId <= 0)
        {
            using var insOrder = conn.CreateCommand();
            insOrder.Transaction = tx;
            insOrder.CommandText = """
                INSERT INTO orders (table_name, is_quick_sale, is_self_service, discount_type, discount_value, tax_type, tax_rate, tax_included, status, note, created_at, updated_at)
                VALUES (@t, @qs, @ss, @dt, @dv, @tt, @tr, @ti, 'open', @note, @now, @now);
                """;
            insOrder.Parameters.AddWithValue("@t", tableName);
            insOrder.Parameters.AddWithValue("@qs", req.IsQuickSale ? 1 : 0);
            insOrder.Parameters.AddWithValue("@ss", req.IsSelfService ? 1 : 0);
            insOrder.Parameters.AddWithValue("@dt", discType);
            insOrder.Parameters.AddWithValue("@dv", discVal);
            insOrder.Parameters.AddWithValue("@tt", taxType);
            insOrder.Parameters.AddWithValue("@tr", taxRate);
            insOrder.Parameters.AddWithValue("@ti", taxInc ? 1 : 0);
            insOrder.Parameters.AddWithValue("@note", req.Note ?? "");
            insOrder.Parameters.AddWithValue("@now", now);
            insOrder.ExecuteNonQuery();
            orderId = insOrder.LastInsertedId;
        }
        else
        {
            using var updOrder = conn.CreateCommand();
            updOrder.Transaction = tx;
            updOrder.CommandText = """
                UPDATE orders
                SET is_self_service = @ss,
                    discount_type = @dt,
                    discount_value = @dv,
                    note = CASE WHEN @note != '' THEN @note ELSE note END,
                    updated_at = @now
                WHERE id = @id
                """;
            updOrder.Parameters.AddWithValue("@id", orderId);
            updOrder.Parameters.AddWithValue("@ss", req.IsSelfService ? 1 : 0);
            updOrder.Parameters.AddWithValue("@dt", discType);
            updOrder.Parameters.AddWithValue("@dv", discVal);
            updOrder.Parameters.AddWithValue("@note", req.Note ?? "");
            updOrder.Parameters.AddWithValue("@now", now);
            updOrder.ExecuteNonQuery();
        }

        if (req.Items.Count > 0)
        {
            using var batchCmd = conn.CreateCommand();
            batchCmd.Transaction = tx;
            batchCmd.CommandText = "SELECT COALESCE(MAX(batch_no), 0) FROM order_items WHERE order_id = @oid";
            batchCmd.Parameters.AddWithValue("@oid", orderId);
            int maxBatch = Convert.ToInt32(batchCmd.ExecuteScalar());
            int nextBatch = maxBatch + 1;

            foreach (var item in req.Items)
            {
                if (item.Quantity <= 0) continue;
                using var insItem = conn.CreateCommand();
                insItem.Transaction = tx;
                insItem.CommandText = """
                    INSERT INTO order_items (order_id, menu_item_id, name, category, station, unit_price, quantity, note, batch_no, kitchen_status, created_at)
                    VALUES (@oid, @mid, @n, @c, @st, @up, @qty, @note, @bno, 'pending', @now)
                    """;
                insItem.Parameters.AddWithValue("@oid", orderId);
                insItem.Parameters.AddWithValue("@mid", item.MenuItemId.HasValue ? item.MenuItemId.Value : DBNull.Value);
                insItem.Parameters.AddWithValue("@n", item.Name);
                insItem.Parameters.AddWithValue("@c", item.Category);
                insItem.Parameters.AddWithValue("@st", string.IsNullOrWhiteSpace(item.Station) ? "Mutfak" : item.Station);
                insItem.Parameters.AddWithValue("@up", item.UnitPrice);
                insItem.Parameters.AddWithValue("@qty", item.Quantity);
                insItem.Parameters.AddWithValue("@note", item.Note ?? "");
                insItem.Parameters.AddWithValue("@bno", nextBatch);
                insItem.Parameters.AddWithValue("@now", now);
                insItem.ExecuteNonQuery();
            }
        }

        tx.Commit();
        return GetOrderById(orderId)!;
    }

    public OrderDto? ToggleSelfService(long orderId, SelfServiceToggleRequest req)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var setParts = new List<string> { "is_self_service = @ss", "updated_at = @now" };
        if (!string.IsNullOrWhiteSpace(req.DiscountType))
            setParts.Add("discount_type = @dt");
        if (req.DiscountValue.HasValue)
            setParts.Add("discount_value = @dv");

        cmd.CommandText = $"UPDATE orders SET {string.Join(", ", setParts)} WHERE id = @id AND status = 'open'";
        cmd.Parameters.AddWithValue("@id", orderId);
        cmd.Parameters.AddWithValue("@ss", req.IsSelfService ? 1 : 0);
        cmd.Parameters.AddWithValue("@now", DateTime.Now.ToString("O"));
        if (!string.IsNullOrWhiteSpace(req.DiscountType))
            cmd.Parameters.AddWithValue("@dt", req.DiscountType);
        if (req.DiscountValue.HasValue)
            cmd.Parameters.AddWithValue("@dv", req.DiscountValue.Value);

        cmd.ExecuteNonQuery();
        return GetOrderById(orderId);
    }

    public OrderDto? AdjustOrderItem(long orderId, long itemId, decimal delta)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        using var sel = conn.CreateCommand();
        sel.Transaction = tx;
        sel.CommandText = "SELECT quantity FROM order_items WHERE id = @iid AND order_id = @oid";
        sel.Parameters.AddWithValue("@iid", itemId);
        sel.Parameters.AddWithValue("@oid", orderId);
        var currentObj = sel.ExecuteScalar();
        if (currentObj == null || currentObj == DBNull.Value) return GetOrderById(orderId);

        var nextQty = Convert.ToDecimal(currentObj) + delta;
        if (nextQty <= 0)
        {
            using var del = conn.CreateCommand();
            del.Transaction = tx;
            del.CommandText = "DELETE FROM order_items WHERE id = @iid AND order_id = @oid";
            del.Parameters.AddWithValue("@iid", itemId);
            del.Parameters.AddWithValue("@oid", orderId);
            del.ExecuteNonQuery();
        }
        else
        {
            using var upd = conn.CreateCommand();
            upd.Transaction = tx;
            upd.CommandText = "UPDATE order_items SET quantity = @q WHERE id = @iid AND order_id = @oid";
            upd.Parameters.AddWithValue("@q", nextQty);
            upd.Parameters.AddWithValue("@iid", itemId);
            upd.Parameters.AddWithValue("@oid", orderId);
            upd.ExecuteNonQuery();
        }

        using var countCmd = conn.CreateCommand();
        countCmd.Transaction = tx;
        countCmd.CommandText = "SELECT COUNT(*) FROM order_items WHERE order_id = @oid";
        countCmd.Parameters.AddWithValue("@oid", orderId);
        var remaining = Convert.ToInt32(countCmd.ExecuteScalar());
        if (remaining == 0)
        {
            using var cancelOrder = conn.CreateCommand();
            cancelOrder.Transaction = tx;
            cancelOrder.CommandText = "UPDATE orders SET status = 'cancelled', closed_at = @now, updated_at = @now WHERE id = @oid";
            cancelOrder.Parameters.AddWithValue("@oid", orderId);
            cancelOrder.Parameters.AddWithValue("@now", DateTime.Now.ToString("O"));
            cancelOrder.ExecuteNonQuery();
        }
        else
        {
            using var touch = conn.CreateCommand();
            touch.Transaction = tx;
            touch.CommandText = "UPDATE orders SET updated_at = @now WHERE id = @oid";
            touch.Parameters.AddWithValue("@oid", orderId);
            touch.Parameters.AddWithValue("@now", DateTime.Now.ToString("O"));
            touch.ExecuteNonQuery();
        }

        tx.Commit();
        return GetOrderById(orderId);
    }

    public OrderDto? UpdateKitchenStatus(long orderId, string nextStatus, string? stationFilter = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var stationSql = string.IsNullOrWhiteSpace(stationFilter) || stationFilter == "Tümü"
            ? ""
            : " AND station = @st";

        cmd.CommandText = $"UPDATE order_items SET kitchen_status = @ks WHERE order_id = @oid AND kitchen_status != 'ready'{stationSql}";
        cmd.Parameters.AddWithValue("@ks", nextStatus);
        cmd.Parameters.AddWithValue("@oid", orderId);
        if (!string.IsNullOrWhiteSpace(stationFilter) && stationFilter != "Tümü")
            cmd.Parameters.AddWithValue("@st", stationFilter);
        cmd.ExecuteNonQuery();

        using var touch = conn.CreateCommand();
        touch.CommandText = "UPDATE orders SET updated_at = @now WHERE id = @oid";
        touch.Parameters.AddWithValue("@oid", orderId);
        touch.Parameters.AddWithValue("@now", DateTime.Now.ToString("O"));
        touch.ExecuteNonQuery();

        return GetOrderById(orderId);
    }

    public OrderDto? PayOrder(long orderId, PayOrderRequest req)
    {
        if (req.IsSelfService.HasValue || !string.IsNullOrWhiteSpace(req.DiscountType) || req.DiscountValue.HasValue)
        {
            ToggleSelfService(orderId, new SelfServiceToggleRequest
            {
                IsSelfService = req.IsSelfService ?? (GetOrderById(orderId)?.IsSelfService ?? false),
                DiscountType = req.DiscountType,
                DiscountValue = req.DiscountValue
            });
        }

        var order = GetOrderById(orderId);
        if (order == null || order.Status != "open") return order;

        using var conn = OpenConnection();
        var now = DateTime.Now.ToString("O");
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE orders
            SET status = 'paid',
                payment_method = @pm,
                paid_amount = @pa,
                waiter_call = 0,
                closed_at = @now,
                updated_at = @now
            WHERE id = @id
            """;
        cmd.Parameters.AddWithValue("@pm", string.IsNullOrWhiteSpace(req.PaymentMethod) ? "Nakit" : req.PaymentMethod);
        cmd.Parameters.AddWithValue("@pa", order.GrandTotal);
        cmd.Parameters.AddWithValue("@now", now);
        cmd.Parameters.AddWithValue("@id", orderId);
        cmd.ExecuteNonQuery();

        return GetOrderById(orderId);
    }

    public OrderDto? CancelOrder(long orderId)
    {
        using var conn = OpenConnection();
        var now = DateTime.Now.ToString("O");
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE orders SET status = 'cancelled', waiter_call = 0, closed_at = @now, updated_at = @now WHERE id = @id";
        cmd.Parameters.AddWithValue("@now", now);
        cmd.Parameters.AddWithValue("@id", orderId);
        cmd.ExecuteNonQuery();
        return GetOrderById(orderId);
    }

    public OrderDto? CallWaiter(string tableName, bool active)
    {
        var order = GetOpenOrderByTable(tableName);
        if (order == null)
        {
            if (!active) return null;
            order = SendOrder(new SendOrderRequest { TableName = tableName });
        }

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE orders SET waiter_call = @wc, updated_at = @now WHERE id = @id";
        cmd.Parameters.AddWithValue("@wc", active ? 1 : 0);
        cmd.Parameters.AddWithValue("@now", DateTime.Now.ToString("O"));
        cmd.Parameters.AddWithValue("@id", order.Id);
        cmd.ExecuteNonQuery();

        return GetOrderById(order.Id);
    }

    public DailySummaryDto GetDailySummary()
    {
        using var conn = OpenConnection();
        var todayPrefix = DateTime.Now.ToString("yyyy-MM-dd");
        var paidToday = GetOrdersInternal(conn, "status = 'paid' AND closed_at LIKE @d", new Dictionary<string, object> { ["@d"] = $"{todayPrefix}%" })
            .OrderByDescending(o => o.ClosedAt)
            .ToList();

        var openCount = GetOrdersInternal(conn, "status = 'open'").Count;

        return new DailySummaryDto
        {
            TotalRevenue = paidToday.Sum(o => o.GrandTotal),
            CashRevenue = paidToday.Where(o => o.PaymentMethod.Contains("Nakit", StringComparison.OrdinalIgnoreCase)).Sum(o => o.GrandTotal),
            CardRevenue = paidToday.Where(o => o.PaymentMethod.Contains("Kart", StringComparison.OrdinalIgnoreCase)).Sum(o => o.GrandTotal),
            PaidOrderCount = paidToday.Count,
            OpenOrderCount = openCount,
            SelfServiceCount = paidToday.Count(o => o.IsSelfService),
            TotalDiscounts = paidToday.Sum(o => o.DiscountAmount),
            RecentPaidOrders = paidToday.Take(20).ToList()
        };
    }

    private List<OrderDto> GetOrdersInternal(MySqlConnection conn, string whereSql, Dictionary<string, object>? parameters = null)
    {
        var orders = new List<OrderDto>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT id, table_name, is_quick_sale, is_self_service, discount_type, discount_value,
                   tax_type, tax_rate, tax_included, status, payment_method, paid_amount, note,
                   waiter_call, created_at, updated_at, closed_at
            FROM orders
            WHERE {whereSql}
            ORDER BY updated_at DESC
            """;

        if (parameters != null)
        {
            foreach (var p in parameters)
                cmd.Parameters.AddWithValue(p.Key, p.Value);
        }

        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                orders.Add(new OrderDto
                {
                    Id = reader.GetInt64(0),
                    TableName = reader.GetString(1),
                    IsQuickSale = ReadBool(reader, 2),
                    IsSelfService = ReadBool(reader, 3),
                    DiscountType = reader.GetString(4),
                    DiscountValue = reader.GetDecimal(5),
                    TaxType = reader.GetString(6),
                    TaxRate = reader.GetDecimal(7),
                    TaxIncluded = ReadBool(reader, 8),
                    Status = reader.GetString(9),
                    PaymentMethod = reader.GetString(10),
                    PaidAmount = reader.GetDecimal(11),
                    Note = reader.GetString(12),
                    WaiterCall = ReadBool(reader, 13),
                    CreatedAt = reader.GetString(14),
                    UpdatedAt = reader.GetString(15),
                    ClosedAt = reader.IsDBNull(16) ? null : reader.GetString(16)
                });
            }
        }

        if (orders.Count == 0) return orders;

        var orderIds = string.Join(",", orders.Select(o => o.Id));
        var itemsByOrder = new Dictionary<long, List<OrderItemDto>>();
        using var itemCmd = conn.CreateCommand();
        itemCmd.CommandText = $"""
            SELECT id, order_id, menu_item_id, name, category, station, unit_price, quantity, note, batch_no, kitchen_status, created_at
            FROM order_items
            WHERE order_id IN ({orderIds})
            ORDER BY batch_no DESC, id ASC
            """;
        using (var itemReader = itemCmd.ExecuteReader())
        {
            while (itemReader.Read())
            {
                var item = new OrderItemDto
                {
                    Id = itemReader.GetInt64(0),
                    OrderId = itemReader.GetInt64(1),
                    MenuItemId = itemReader.IsDBNull(2) ? null : itemReader.GetInt64(2),
                    Name = itemReader.GetString(3),
                    Category = itemReader.GetString(4),
                    Station = itemReader.GetString(5),
                    UnitPrice = itemReader.GetDecimal(6),
                    Quantity = itemReader.GetDecimal(7),
                    Note = itemReader.GetString(8),
                    BatchNo = itemReader.GetInt32(9),
                    KitchenStatus = itemReader.GetString(10),
                    CreatedAt = itemReader.GetString(11)
                };

                if (!itemsByOrder.TryGetValue(item.OrderId, out var list))
                {
                    list = new List<OrderItemDto>();
                    itemsByOrder[item.OrderId] = list;
                }
                list.Add(item);
            }
        }

        foreach (var order in orders)
        {
            if (itemsByOrder.TryGetValue(order.Id, out var items))
            {
                order.Items = items;
                int maxBatch = items.Max(i => i.BatchNo);
                bool hasMultipleBatches = items.Any(i => i.BatchNo < maxBatch);
                foreach (var it in items)
                {
                    it.IsNewAddition = hasMultipleBatches && it.BatchNo == maxBatch && it.KitchenStatus != "ready";
                }
            }
            ComputeTotals(order);
        }

        return orders;
    }

    public static void ComputeTotals(OrderDto order)
    {
        order.Subtotal = Math.Round(order.Items.Sum(i => i.UnitPrice * i.Quantity), 2);
        order.ItemVarietyCount = order.Items.Count;
        order.TotalQuantity = order.Items.Sum(i => i.Quantity);

        if (order.IsSelfService && order.DiscountValue > 0 && order.Subtotal > 0)
        {
            order.DiscountAmount = order.DiscountType == "fixed"
                ? Math.Min(order.Subtotal, Math.Round(order.DiscountValue, 2))
                : Math.Round(order.Subtotal * (order.DiscountValue / 100m), 2);
        }
        else
        {
            order.DiscountAmount = 0;
        }

        var afterDiscount = Math.Max(0, order.Subtotal - order.DiscountAmount);

        if (afterDiscount > 0 && order.TaxRate > 0)
        {
            if (order.TaxType == "fixed")
            {
                order.TaxAmount = Math.Round(order.TaxRate, 2);
            }
            else
            {
                order.TaxAmount = order.TaxIncluded
                    ? Math.Round(afterDiscount - (afterDiscount / (1m + (order.TaxRate / 100m))), 2)
                    : Math.Round(afterDiscount * (order.TaxRate / 100m), 2);
            }
        }
        else
        {
            order.TaxAmount = 0;
        }

        order.GrandTotal = order.TaxIncluded
            ? afterDiscount
            : afterDiscount + order.TaxAmount;

        if (DateTime.TryParse(order.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var created))
        {
            order.ElapsedMinutes = Math.Max(0, (int)(DateTime.Now - created).TotalMinutes);
        }

        if (order.Items.Count == 0 || order.Items.All(i => i.KitchenStatus == "ready"))
            order.KitchenOverallStatus = "ready";
        else if (order.Items.Any(i => i.KitchenStatus == "preparing"))
            order.KitchenOverallStatus = "preparing";
        else
            order.KitchenOverallStatus = "pending";
    }

    private static bool ReadBool(MySqlDataReader reader, int ordinal)
    {
        return Convert.ToInt32(reader.GetValue(ordinal)) != 0;
    }

    private static decimal ParseDecimal(string text, decimal fallback)
    {
        return decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }
}
