-- 0002: purchase orders (run 3). Constraints repeat the PurchaseOrder rules as defense in depth.
CREATE TABLE purchase_orders (
    id         uuid         PRIMARY KEY,
    supplier   varchar(100) NOT NULL CHECK (length(btrim(supplier)) BETWEEN 1 AND 100),
    status     varchar(10)  NOT NULL CHECK (status IN ('open', 'received', 'cancelled')),
    version    integer      NOT NULL CHECK (version >= 1),
    created_at timestamptz  NOT NULL DEFAULT now()
);

CREATE TABLE purchase_order_lines (
    order_id uuid        NOT NULL REFERENCES purchase_orders (id),
    line_no  smallint    NOT NULL CHECK (line_no BETWEEN 1 AND 50),       -- 1 to 50 lines
    sku      varchar(32) NOT NULL CHECK (sku ~ '^[A-Z0-9-]{1,32}$'),
    ordered  integer     NOT NULL CHECK (ordered BETWEEN 1 AND 1000000),
    received integer     NOT NULL DEFAULT 0 CHECK (received >= 0 AND received <= ordered), -- never more than ordered
    PRIMARY KEY (order_id, line_no),
    UNIQUE (order_id, sku)                                                -- a SKU on at most one line
);

-- The list slice filters by status and pages by creation order.
CREATE INDEX purchase_orders_by_status ON purchase_orders (status, created_at, id);
