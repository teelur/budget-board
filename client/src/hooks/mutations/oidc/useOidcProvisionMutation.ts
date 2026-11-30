import { useMutation } from "@tanstack/react-query";
import { IOidcProvisionRequest } from "~/models/oidc";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useOidcProvisionMutation = () => {
  const { request } = useAuth();

  return useMutation({
    mutationFn: async (provisionRequest: IOidcProvisionRequest) =>
      await request({
        url: "/api/oidc/provision",
        method: "POST",
        data: provisionRequest,
      }),
  });
};
