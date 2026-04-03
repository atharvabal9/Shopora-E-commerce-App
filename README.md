# ARKHE — E-Commerce Platform
### Built with C# · ASP.NET Core 8 · Entity Framework Core · SQLite · JWT Auth

---

## 🚀 Quick Start

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Run the App

```bash
# 1. Navigate to project folder
cd ECommerceApp

# 2. Restore NuGet packages
dotnet restore

# 3. Run the application (auto-creates & seeds the database)
dotnet run

# 4. Open in browser
#    Frontend:  https://localhost:5001
#    Swagger:   https://localhost:5001/swagger
```

---

## 🏗️ Project Structure

```
ECommerceApp/
├── Controllers/
│   └── Controllers.cs        # Auth, Products, Categories, Cart, Orders, Reviews, Coupons
├── Data/
│   ├── AppDbContext.cs        # EF Core DbContext + model config
│   └── DbSeeder.cs           # Seed data (users, products, categories, coupons)
├── DTOs/
│   └── DTOs.cs               # All request/response transfer objects
├── Middleware/
│   └── ExceptionHandlingMiddleware.cs  # Global error handling
├── Models/
│   └── Models.cs             # Domain entities (User, Product, Order, Cart, etc.)
├── Services/
│   └── Services.cs           # Business logic (Auth, Product, Cart, Order, Category)
├── wwwroot/
│   └── index.html            # Full frontend SPA (talks to the API)
├── appsettings.json          # Config (connection string, JWT settings)
├── Program.cs                # App setup + middleware pipeline
└── ECommerceApp.csproj       # Project + NuGet packages
```

---

## 🔑 Default Credentials

| Role     | Email              | Password       |
|----------|--------------------|----------------|
| Admin    | admin@arkhe.com    | Admin@123      |
| Customer | jane@example.com   | Customer@123   |

---

## 📡 API Endpoints

### Auth
| Method | Endpoint            | Auth     | Description          |
|--------|---------------------|----------|----------------------|
| POST   | /api/auth/register  | Public   | Create account        |
| POST   | /api/auth/login     | Public   | Login, get JWT token  |
| GET    | /api/auth/me        | Bearer   | Current user info     |

### Products
| Method | Endpoint                  | Auth      | Description              |
|--------|---------------------------|-----------|--------------------------|
| GET    | /api/products             | Public    | List + filter products    |
| GET    | /api/products/featured    | Public    | Featured products         |
| GET    | /api/products/{slug}      | Public    | Product detail by slug    |
| POST   | /api/products             | Admin     | Create product            |
| PATCH  | /api/products/{id}        | Admin     | Update product            |
| DELETE | /api/products/{id}        | Admin     | Soft-delete product       |

### Categories
| Method | Endpoint                  | Auth   | Description        |
|--------|---------------------------|--------|--------------------|
| GET    | /api/categories           | Public | List all categories |
| GET    | /api/categories/{slug}    | Public | Category by slug   |
| POST   | /api/categories           | Admin  | Create category    |

### Cart
| Method | Endpoint                  | Auth   | Description        |
|--------|---------------------------|--------|--------------------|
| GET    | /api/cart                 | Any    | View cart          |
| POST   | /api/cart/items           | Any    | Add item           |
| PUT    | /api/cart/items/{id}      | Any    | Update item qty    |
| DELETE | /api/cart/items/{id}      | Any    | Remove item        |
| DELETE | /api/cart                 | Any    | Clear cart         |

### Orders
| Method | Endpoint                  | Auth      | Description              |
|--------|---------------------------|-----------|--------------------------|
| GET    | /api/orders               | Bearer    | My orders (or all if Admin) |
| GET    | /api/orders/{id}          | Bearer    | Order detail             |
| POST   | /api/orders               | Bearer    | Checkout (create order)  |
| PATCH  | /api/orders/{id}/status   | Admin     | Update order status      |

### Reviews & Coupons
| Method | Endpoint                  | Auth   | Description              |
|--------|---------------------------|--------|--------------------------|
| GET    | /api/reviews?productId=1  | Public | Product reviews           |
| POST   | /api/reviews              | Bearer | Leave a review            |
| POST   | /api/coupons/validate     | Public | Validate coupon code      |

---

## 🗄️ Database

Uses **SQLite** out of the box — no setup needed. The file `ecommerce.db` is auto-created
in the project root on first run.

To switch to **SQL Server**, update `appsettings.json` and the package:
```bash
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
```
```json
"ConnectionStrings": {
  "Default": "Server=.;Database=ECommerceDb;Trusted_Connection=True;"
}
```
And change `UseSqlite` → `UseSqlServer` in `Program.cs`.

---

## 🔐 JWT Configuration

Edit `appsettings.json`:
```json
"Jwt": {
  "Key": "YOUR_SUPER_SECRET_KEY_MIN_32_CHARS",
  "Issuer": "ECommerceApp",
  "Audience": "ECommerceApp",
  "ExpiryHours": 24
}
```

---

## 💳 Sample Coupon Codes

| Code        | Type       | Value  | Minimum  |
|-------------|------------|--------|----------|
| WELCOME10   | 10% off    | 10%    | $50      |
| ARKHE20     | $20 off    | $20    | $100     |
| FREESHIP    | Free ship  | $9.99  | None     |

---

## 🛠️ Built With

| Technology                | Purpose                          |
|---------------------------|----------------------------------|
| ASP.NET Core 8            | Web framework / REST API         |
| Entity Framework Core 8   | ORM / database access            |
| SQLite                    | Database (dev-ready, no setup)   |
| JWT Bearer                | Authentication & authorization   |
| BCrypt.Net                | Password hashing                 |
| Swagger / Swashbuckle     | API documentation                |
| ASP.NET Core Session      | Guest cart management            |

---

## 🏛️ Architecture

```
Client (HTML/JS SPA)
        │
        ▼
  Controllers  ←── JWT Middleware ←── Auth
        │
        ▼
    Services  (ProductService, OrderService, CartService, AuthService)
        │
        ▼
  AppDbContext  (Entity Framework Core)
        │
        ▼
    SQLite DB  (ecommerce.db)
```

**Patterns used:**
- Repository-like Service Layer
- DTO pattern (no model leakage to client)
- Soft deletes on Products
- Order snapshotting (price/name captured at checkout)
- Session-based guest cart + user cart merging
- Global exception middleware

---

*Made with C# & ❤️*
