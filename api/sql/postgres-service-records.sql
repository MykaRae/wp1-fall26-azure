CREATE TABLE IF NOT EXISTS public.service_records (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    service_name VARCHAR(200) NOT NULL,
    environment VARCHAR(100) NOT NULL,
    status VARCHAR(100) NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Grant the API's Entra-managed database role the minimum required runtime access.
-- Replace cdev_f26_sNN_app with the PostgreSQL role configured as POSTGRES_USERNAME.
GRANT USAGE ON SCHEMA public TO cdev_f26_sNN_app;
GRANT SELECT, INSERT ON TABLE public.service_records TO cdev_f26_sNN_app;
GRANT USAGE ON SEQUENCE public.service_records_id_seq TO cdev_f26_sNN_app;
