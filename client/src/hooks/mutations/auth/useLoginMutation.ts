import { useMutation } from "@tanstack/react-query";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export type LoginData = {
  username: string;
  password: string;
  rememberMe: boolean;
  twoFactorCode?: string;
  recoveryCode?: string;
};

export const useLoginMutation = () => {
  const { request } = useAuth();

  return useMutation({
    mutationFn: async (loginData: LoginData) =>
      await request({
        url: "/api/login",
        method: "POST",
        data: {
          username: loginData.username,
          password: loginData.password,
          twoFactorCode: loginData.twoFactorCode,
          recoveryCode: loginData.recoveryCode,
        },
        params: {
          rememberMe: loginData.rememberMe,
        },
      }),
  });
};
