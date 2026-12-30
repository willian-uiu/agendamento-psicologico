import * as React from "react";
import { AlertCircle, AlertTriangle, CheckCircle2, Info } from "lucide-react";
import { cn } from "@/lib/cn";

export type AlertVariant = "info" | "sage" | "amber" | "danger";

const variantStyles: Record<AlertVariant, string> = {
  info: "bg-surface-subtle border-line-strong/60 text-ink",
  sage: "bg-sage-soft border-sage-border text-sage-text",
  amber: "bg-amber-soft border-amber-border text-amber-text",
  danger: "bg-danger-soft border-danger-border text-danger-text",
};

const icons: Record<AlertVariant, React.ComponentType<{ className?: string }>> = {
  info: Info,
  sage: CheckCircle2,
  amber: AlertTriangle,
  danger: AlertCircle,
};

export interface AlertProps extends React.HTMLAttributes<HTMLDivElement> {
  variant?: AlertVariant;
  title?: string;
}

export function Alert({ variant = "info", title, className, children, role, ...props }: AlertProps) {
  const Icon = icons[variant];
  const resolvedRole = role ?? (variant === "danger" || variant === "amber" ? "alert" : "status");

  return (
    <div
      role={resolvedRole}
      className={cn(
        "flex items-start gap-3 rounded-xl border px-4 py-3.5 text-sm leading-relaxed",
        variantStyles[variant],
        className
      )}
      {...props}
    >
      <Icon className="h-4 w-4 shrink-0 mt-0.5" aria-hidden="true" />
      <div className="min-w-0 flex-1 space-y-1">
        {title && <p className="font-semibold">{title}</p>}
        <div>{children}</div>
      </div>
    </div>
  );
}
